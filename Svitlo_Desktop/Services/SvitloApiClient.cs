using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Svitlo_Contracts.Ask;
using Svitlo_Contracts.Auth;
using Svitlo_Contracts.Schedules;
using Svitlo_Contracts.Settings;
using Svitlo_Desktop.Dto;
using Svitlo_Desktop.Exceptions;
using Svitlo_Desktop.Services.Interfaces;

namespace Svitlo_Desktop.Services
{
    /// <summary>
    /// <see cref="ISvitloApiClient"/> over the named <see cref="HttpClient"/> <see cref="HttpClientName"/> (FR-25). It is a
    /// singleton because it holds the session; it takes a new client from <see cref="IHttpClientFactory"/> for each call.
    /// Certificate validation is left to the platform and never overridden. Tokens and passwords are never logged.
    /// </summary>
    public sealed class SvitloApiClient : ISvitloApiClient
    {
        public const string HttpClientName = "SvitloApi";

        private const int MaxMessageLength = 200;

        private const string AskStreamEnded = "The connection to the server ended before the answer was complete.";

        private const string AskUnreadable = "The server sent an answer the app cannot read.";

        private readonly IHttpClientFactory _httpClients;
        private readonly ApiSettings _settings;
        private readonly ITokenStore _tokenStore;
        private readonly ILogger<SvitloApiClient> _logger;
        private readonly SemaphoreSlim _sessionLock = new SemaphoreSlim(1, 1);
        private string? _accessToken;

        public SvitloApiClient(IHttpClientFactory httpClients, ApiSettings settings, ITokenStore tokenStore, ILogger<SvitloApiClient> logger)
        {
            _httpClients = httpClients;
            _settings = settings;
            _tokenStore = tokenStore;
            _logger = logger;
        }

        public bool IsConfigured => _settings.IsConfigured;

        public bool IsSignedIn => Volatile.Read(ref _accessToken) != null;

        public async Task<ServerHealth> CheckHealthAsync(CancellationToken cancellationToken)
        {
            if (!IsConfigured)
            {
                return new ServerHealth(false, "Server not configured");
            }

            try
            {
                using (HttpResponseMessage response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, "health"), ApiSettings.HealthTimeout, cancellationToken))
                {
                    if (response.IsSuccessStatusCode)
                    {
                        return new ServerHealth(true, null);
                    }

                    // The 503 body is a HealthResponse, whose "reason" ReadProblemAsync also reads.
                    return new ServerHealth(false, await ReadProblemAsync(response, cancellationToken));
                }
            }
            catch (ApiUnavailableException ex)
            {
                return new ServerHealth(false, ex.Message);
            }
        }

        public async Task<ResumeResult> ResumeSessionAsync(CancellationToken cancellationToken)
        {
            await _sessionLock.WaitAsync(cancellationToken);
            try
            {
                string? refreshToken = _tokenStore.Read();
                if (refreshToken == null)
                {
                    return ResumeResult.NoSession;
                }

                try
                {
                    await RenewAsync(refreshToken, cancellationToken);
                    return ResumeResult.Resumed;
                }
                catch (SessionExpiredException)
                {
                    return ResumeResult.Expired;
                }
            }
            finally
            {
                _sessionLock.Release();
            }
        }

        public async Task SignInAsync(string login, string password, CancellationToken cancellationToken)
        {
            TokenResponse tokens = await PostAnonymousAsync<TokenResponse>("api/v1/auth/sign-in", new SignInRequest(login, password), cancellationToken);
            Accept(tokens);
            _logger.LogInformation("Signed in.");
        }

        public async Task RegisterAsync(string login, string password, CancellationToken cancellationToken)
        {
            TokenResponse tokens = await PostAnonymousAsync<TokenResponse>("api/v1/auth/register", new RegisterRequest(login, password), cancellationToken);
            Accept(tokens);
            _logger.LogInformation("Registered and signed in.");
        }

        public async Task SignOutAsync(CancellationToken cancellationToken)
        {
            // Taken under the session lock, so a renewal that is still running cannot sign the user back in afterwards.
            string? refreshToken;
            await _sessionLock.WaitAsync(cancellationToken);
            try
            {
                refreshToken = _tokenStore.Read();
                Forget();
            }
            finally
            {
                _sessionLock.Release();
            }

            _logger.LogInformation("Signed out.");
            if (refreshToken == null || !IsConfigured)
            {
                return;
            }

            try
            {
                using (HttpResponseMessage response = await SendAsync(
                    () => new HttpRequestMessage(HttpMethod.Post, "api/v1/auth/sign-out") { Content = JsonContent.Create(new SignOutRequest(refreshToken)) },
                    _settings.RequestTimeout,
                    cancellationToken))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        _logger.LogWarning("The server did not confirm the sign-out (HTTP {Status}).", (int)response.StatusCode);
                    }
                }
            }
            catch (ApiUnavailableException ex)
            {
                _logger.LogWarning("The server could not be told about the sign-out: {Reason}", ex.Message);
            }
        }

        public async Task ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken cancellationToken)
        {
            using (HttpResponseMessage response = await SendAuthorizedAsync(
                HttpMethod.Post, "api/v1/auth/change-password", new ChangePasswordRequest(currentPassword, newPassword), cancellationToken))
            {
                _logger.LogInformation("Password changed.");
            }
        }

        public async Task<SubmitScheduleResponse> SubmitScheduleAsync(string scheduleJson, DateTimeOffset fetchedAtUtc, CancellationToken cancellationToken)
        {
            SubmitScheduleRequest request = new SubmitScheduleRequest(scheduleJson, fetchedAtUtc);
            using (HttpResponseMessage response = await SendAuthorizedAsync(HttpMethod.Post, "api/v1/schedules", request, cancellationToken))
            {
                return await ReadAsync<SubmitScheduleResponse>(response, cancellationToken);
            }
        }

        public async Task<IReadOnlyList<DateOnly>> GetDatesAsync(string queue, CancellationToken cancellationToken)
        {
            using (HttpResponseMessage response = await SendAuthorizedAsync(HttpMethod.Get, QueuePath(queue) + "/dates", null, cancellationToken))
            {
                return await ReadAsync<List<DateOnly>>(response, cancellationToken);
            }
        }

        public async Task<IReadOnlyList<VersionSummaryDto>> GetVersionsAsync(string queue, DateOnly date, CancellationToken cancellationToken)
        {
            using (HttpResponseMessage response = await SendAuthorizedAsync(HttpMethod.Get, DatePath(queue, date) + "/versions", null, cancellationToken))
            {
                return await ReadAsync<List<VersionSummaryDto>>(response, cancellationToken);
            }
        }

        public async Task<VersionDto> GetVersionAsync(string queue, DateOnly date, int version, CancellationToken cancellationToken)
        {
            string path = DatePath(queue, date) + "/versions/" + version.ToString(CultureInfo.InvariantCulture);
            using (HttpResponseMessage response = await SendAuthorizedAsync(HttpMethod.Get, path, null, cancellationToken))
            {
                return await ReadAsync<VersionDto>(response, cancellationToken);
            }
        }

        public async Task<string?> GetSelectedQueueAsync(CancellationToken cancellationToken)
        {
            using (HttpResponseMessage response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/settings/queue", null, cancellationToken))
            {
                QueueSettingDto setting = await ReadAsync<QueueSettingDto>(response, cancellationToken);
                return setting.Queue;
            }
        }

        public async Task SetSelectedQueueAsync(string queue, CancellationToken cancellationToken)
        {
            using (HttpResponseMessage response = await SendAuthorizedAsync(HttpMethod.Put, "api/v1/settings/queue", new QueueSettingDto(queue), cancellationToken))
            {
            }
        }

        public async IAsyncEnumerable<AskStreamEvent> AskAsync(
            string question,
            string queue,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            using (CancellationTokenSource timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeoutSource.CancelAfter(_settings.AskTimeout);
                HttpResponseMessage? response = null;
                Stream? opened = null;
                AskFailed? failure = null;
                try
                {
                    // Only the whole-answer timeout above applies, so a slow answer always ends as AskFailed, never as "server unavailable".
                    response = await SendAuthorizedAsync(
                        HttpMethod.Post,
                        "api/v1/ask",
                        new AskRequest(question, queue),
                        Timeout.InfiniteTimeSpan,
                        HttpCompletionOption.ResponseHeadersRead,
                        timeoutSource.Token);
                    opened = await response.Content.ReadAsStreamAsync(timeoutSource.Token);
                }
                catch (ApiUnavailableException ex) when (ex.Message == AskEventNames.NotAvailableTitle)
                {
                    response?.Dispose();
                    throw new AskUnavailableException(ex.Message);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    response?.Dispose();
                    failure = new AskFailed(AskTookTooLong());
                }
                catch (Exception ex) when (response != null && (ex is IOException || ex is HttpRequestException))
                {
                    _logger.LogWarning(ex, "The Ask answer stream could not be opened.");
                    response.Dispose();
                    failure = new AskFailed(AskStreamEnded);
                }

                if (failure != null)
                {
                    yield return failure;
                    yield break;
                }

                using (response!)
                using (Stream stream = opened!)
                {
                    IAsyncEnumerator<SseItem<string>> events = SseParser.Create(stream).EnumerateAsync(timeoutSource.Token).GetAsyncEnumerator(timeoutSource.Token);
                    try
                    {
                        while (true)
                        {
                            AskStreamEvent? next;
                            bool done = false;
                            try
                            {
                                if (!await events.MoveNextAsync())
                                {
                                    next = new AskFailed(AskStreamEnded);
                                }
                                else
                                {
                                    done = events.Current.EventType == AskEventNames.Done;
                                    next = ToAskEvent(events.Current);
                                }
                            }
                            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                            {
                                next = new AskFailed(AskTookTooLong());
                            }
                            catch (Exception ex) when (ex is IOException || ex is HttpRequestException)
                            {
                                _logger.LogWarning(ex, "The Ask answer stream broke.");
                                next = new AskFailed(AskStreamEnded);
                            }

                            if (done)
                            {
                                yield break;
                            }

                            if (next == null)
                            {
                                continue;
                            }

                            yield return next;
                            if (next is AskFailed)
                            {
                                yield break;
                            }
                        }
                    }
                    finally
                    {
                        await events.DisposeAsync();
                    }
                }
            }
        }

        private string AskTookTooLong()
        {
            return "The answer took longer than " + _settings.AskTimeout.TotalSeconds.ToString(CultureInfo.InvariantCulture) + " s.";
        }

        /// <summary>Cuts a message from the server to <see cref="MaxMessageLength"/> characters.</summary>
        private static string LimitMessage(string message)
        {
            return message.Length > MaxMessageLength ? message.Substring(0, MaxMessageLength) : message;
        }

        /// <summary>Turns one server-sent event into an <see cref="AskStreamEvent"/>; null for <c>done</c> and unknown types.</summary>
        private static AskStreamEvent? ToAskEvent(SseItem<string> item)
        {
            try
            {
                switch (item.EventType)
                {
                    case AskEventNames.Query:
                        AskQueryDto? query = JsonSerializer.Deserialize<AskQueryDto>(item.Data, JsonSerializerOptions.Web);
                        return query == null ? new AskFailed(AskUnreadable) : new AskUnderstood(query);
                    case AskEventNames.Delta:
                        AskTextDto? text = JsonSerializer.Deserialize<AskTextDto>(item.Data, JsonSerializerOptions.Web);
                        return text == null ? new AskFailed(AskUnreadable) : new AskText(text.Text);
                    case AskEventNames.Error:
                        AskErrorDto? error = JsonSerializer.Deserialize<AskErrorDto>(item.Data, JsonSerializerOptions.Web);
                        string message = string.IsNullOrWhiteSpace(error?.Message) ? AskUnreadable : error.Message;
                        return new AskFailed(LimitMessage(message));
                    default:
                        return null;
                }
            }
            catch (JsonException)
            {
                return new AskFailed(AskUnreadable);
            }
        }

        private static string QueuePath(string queue)
        {
            return "api/v1/queues/" + Uri.EscapeDataString(queue);
        }

        private static string DatePath(string queue, DateOnly date)
        {
            return QueuePath(queue) + "/dates/" + date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        /// <summary>Sends a request with the access token; on 401 renews the token once and sends it again.</summary>
        private Task<HttpResponseMessage> SendAuthorizedAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
        {
            return SendAuthorizedAsync(method, path, body, _settings.RequestTimeout, HttpCompletionOption.ResponseContentRead, cancellationToken);
        }

        /// <summary>
        /// Sends a request with the access token; on 401 renews the token once and sends it again. With
        /// <see cref="HttpCompletionOption.ResponseHeadersRead"/> the body is left for the caller to stream.
        /// </summary>
        private async Task<HttpResponseMessage> SendAuthorizedAsync(
            HttpMethod method,
            string path,
            object? body,
            TimeSpan timeout,
            HttpCompletionOption completion,
            CancellationToken cancellationToken)
        {
            string accessToken = Volatile.Read(ref _accessToken) ?? throw new SessionExpiredException("Not signed in");
            HttpResponseMessage response = await SendAsync(() => CreateRequest(method, path, body, accessToken), timeout, completion, cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                response.Dispose();
                string renewed = await RenewAfterRejectionAsync(accessToken, cancellationToken);
                response = await SendAsync(() => CreateRequest(method, path, body, renewed), timeout, completion, cancellationToken);
                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    // A fresh token was refused too, for example because the account no longer exists.
                    response.Dispose();
                    throw Expire();
                }
            }

            await ThrowOnErrorAsync(response, cancellationToken);
            return response;
        }

        private static HttpRequestMessage CreateRequest(HttpMethod method, string path, object? body, string accessToken)
        {
            HttpRequestMessage request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            if (body != null)
            {
                request.Content = JsonContent.Create(body, body.GetType());
            }

            return request;
        }

        /// <summary>
        /// Renews the access token after the server rejected <paramref name="rejectedToken"/>. Concurrent callers share one
        /// renewal, because the server refuses a refresh token that was already used.
        /// </summary>
        private async Task<string> RenewAfterRejectionAsync(string rejectedToken, CancellationToken cancellationToken)
        {
            await _sessionLock.WaitAsync(cancellationToken);
            try
            {
                string? current = Volatile.Read(ref _accessToken);
                if (current != null && current != rejectedToken)
                {
                    return current;
                }

                string refreshToken = _tokenStore.Read() ?? throw Expire();
                await RenewAsync(refreshToken, cancellationToken);
                return Volatile.Read(ref _accessToken) ?? throw Expire();
            }
            finally
            {
                _sessionLock.Release();
            }
        }

        /// <summary>Exchanges the refresh token for new tokens. A rejection forgets the session.</summary>
        private async Task RenewAsync(string refreshToken, CancellationToken cancellationToken)
        {
            try
            {
                TokenResponse tokens = await PostAnonymousAsync<TokenResponse>("api/v1/auth/refresh", new RefreshRequest(refreshToken), cancellationToken);
                Accept(tokens);
            }
            catch (ApiRequestException ex) when (ex.StatusCode == (int)HttpStatusCode.Unauthorized)
            {
                throw Expire();
            }
        }

        private SessionExpiredException Expire()
        {
            Forget();
            _logger.LogInformation("The server rejected the saved session.");
            return new SessionExpiredException(SessionExpiredException.ExpiredMessage);
        }

        private void Accept(TokenResponse tokens)
        {
            _tokenStore.Write(tokens.RefreshToken);
            Volatile.Write(ref _accessToken, tokens.AccessToken);
        }

        private void Forget()
        {
            Volatile.Write(ref _accessToken, null);
            _tokenStore.Delete();
        }

        private async Task<T> PostAnonymousAsync<T>(string path, object body, CancellationToken cancellationToken)
        {
            using (HttpResponseMessage response = await SendAsync(
                () => new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body, body.GetType()) },
                _settings.RequestTimeout,
                cancellationToken))
            {
                await ThrowOnErrorAsync(response, cancellationToken);
                return await ReadAsync<T>(response, cancellationToken);
            }
        }

        /// <summary>Sends one request with its own timeout, turning network failures and timeouts into <see cref="ApiUnavailableException"/>.</summary>
        private Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> createRequest, TimeSpan timeout, CancellationToken cancellationToken)
        {
            return SendAsync(createRequest, timeout, HttpCompletionOption.ResponseContentRead, cancellationToken);
        }

        /// <summary>
        /// Sends one request with its own timeout, turning network failures and timeouts into <see cref="ApiUnavailableException"/>.
        /// The timeout covers the response headers, and with <see cref="HttpCompletionOption.ResponseContentRead"/> also the body.
        /// </summary>
        private async Task<HttpResponseMessage> SendAsync(
            Func<HttpRequestMessage> createRequest,
            TimeSpan timeout,
            HttpCompletionOption completion,
            CancellationToken cancellationToken)
        {
            if (_settings.BaseUrl == null)
            {
                throw new ApiUnavailableException("Server not configured");
            }

            HttpClient client = _httpClients.CreateClient(HttpClientName);
            client.BaseAddress = _settings.BaseUrl;
            client.Timeout = Timeout.InfiniteTimeSpan;
            using (CancellationTokenSource timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            using (HttpRequestMessage request = createRequest())
            {
                timeoutSource.CancelAfter(timeout);
                try
                {
                    return await client.SendAsync(request, completion, timeoutSource.Token);
                }
                catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new ApiUnavailableException("The server did not answer within " + timeout.TotalSeconds.ToString(CultureInfo.InvariantCulture) + " s.", ex);
                }
                catch (HttpRequestException ex)
                {
                    _logger.LogWarning(ex, "The API could not be reached.");
                    throw new ApiUnavailableException(ex.Message, ex);
                }
            }
        }

        private static async Task ThrowOnErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            if (response.IsSuccessStatusCode)
            {
                return;
            }

            string message = await ReadProblemAsync(response, cancellationToken);
            response.Dispose();
            if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
            {
                throw new ApiUnavailableException(message);
            }

            throw new ApiRequestException((int)response.StatusCode, message);
        }

        /// <summary>Returns the problem-details title (or detail), or a generic text with the status code.</summary>
        private static async Task<string> ReadProblemAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            string fallback = ApiRequestException.NoTitlePrefix + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ".";
            try
            {
                string text = await response.Content.ReadAsStringAsync(cancellationToken);
                using (JsonDocument document = JsonDocument.Parse(text))
                {
                    if (document.RootElement.ValueKind != JsonValueKind.Object)
                    {
                        return fallback;
                    }

                    foreach (string name in new[] { "title", "detail", "reason" })
                    {
                        if (document.RootElement.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String)
                        {
                            string? message = value.GetString();
                            if (!string.IsNullOrWhiteSpace(message))
                            {
                                return LimitMessage(message);
                            }
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is HttpRequestException || ex is IOException)
            {
            }

            return fallback;
        }

        private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            T? value = await TryReadAsync<T>(response, cancellationToken);
            if (value == null)
            {
                throw new ApiRequestException((int)response.StatusCode, "The server sent a response the app cannot read.");
            }

            return value;
        }

        private static async Task<T?> TryReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            try
            {
                return await response.Content.ReadFromJsonAsync<T>(cancellationToken);
            }
            catch (Exception ex) when (ex is JsonException || ex is NotSupportedException)
            {
                return default;
            }
        }
    }
}
