using System.Net;
using System.Net.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Svitlo_Desktop.Dto;
using Svitlo_Desktop.Exceptions;
using Svitlo_Desktop.Services;
using Svitlo_Desktop.Services.Interfaces;
using Svitlo_Desktop.Tests.TestDoubles;

namespace Svitlo_Desktop.Tests.Services
{
    public class SvitloApiClientTests
    {
        private static readonly Uri BaseUrl = new Uri("https://svitlo.test/");

        private static SvitloApiClient CreateClient(FakeHttpHandler handler, ITokenStore tokens, TimeSpan? timeout = null)
        {
            ApiSettings settings = new ApiSettings(BaseUrl, timeout ?? TimeSpan.FromSeconds(15));
            return new SvitloApiClient(new FakeHttpClientFactory(handler), settings, tokens, NullLogger<SvitloApiClient>.Instance);
        }

        private static string Tokens(string access, string refresh)
        {
            return "{\"accessToken\":\"" + access + "\",\"accessTokenExpiresAtUtc\":\"2026-12-03T10:15:00Z\"," +
                "\"refreshToken\":\"" + refresh + "\",\"refreshTokenExpiresAtUtc\":\"2027-01-02T10:00:00Z\"}";
        }

        private static HttpResponseMessage Problem(HttpStatusCode status, string title)
        {
            return FakeHttpHandler.Json(status, "{\"title\":\"" + title + "\",\"status\":" + (int)status + "}");
        }

        [Fact(DisplayName = "Reports the server as available when /health answers 200")]
        public async Task Health_200_IsAvailable()
        {
            FakeHttpHandler handler = new FakeHttpHandler(request => Task.FromResult(FakeHttpHandler.Json(HttpStatusCode.OK, "{\"status\":\"Healthy\"}")));

            ServerHealth health = await CreateClient(handler, new InMemoryTokenStore()).CheckHealthAsync(CancellationToken.None);

            Assert.True(health.IsAvailable);
            Assert.Equal("/health", handler.Requests.Single().Path);
        }

        [Fact(DisplayName = "Reports the 503 reason, such as a schema mismatch, when /health is unavailable")]
        public async Task Health_503_ReturnsReason()
        {
            FakeHttpHandler handler = new FakeHttpHandler(request => Task.FromResult(
                FakeHttpHandler.Json(HttpStatusCode.ServiceUnavailable, "{\"status\":\"Unhealthy\",\"reason\":\"Database schema mismatch\"}")));

            ServerHealth health = await CreateClient(handler, new InMemoryTokenStore()).CheckHealthAsync(CancellationToken.None);

            Assert.False(health.IsAvailable);
            Assert.Equal("Database schema mismatch", health.Reason);
        }

        [Fact(DisplayName = "Reports the server as unavailable, without throwing, when the connection fails")]
        public async Task Health_ConnectionFailure_IsUnavailable()
        {
            FakeHttpHandler handler = new FakeHttpHandler(request => throw new HttpRequestException("No such host is known."));

            ServerHealth health = await CreateClient(handler, new InMemoryTokenStore()).CheckHealthAsync(CancellationToken.None);

            Assert.False(health.IsAvailable);
            Assert.Equal("No such host is known.", health.Reason);
        }

        [Fact(DisplayName = "Gives up on /health after 5 seconds even when the request timeout is longer")]
        public async Task Health_SlowServer_TimesOutAfterFiveSeconds()
        {
            FakeHttpHandler handler = new FakeHttpHandler(async (request, cancellationToken) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
                return FakeHttpHandler.Json(HttpStatusCode.OK, "{}");
            });
            System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();

            ServerHealth health = await CreateClient(handler, new InMemoryTokenStore(), TimeSpan.FromSeconds(60)).CheckHealthAsync(CancellationToken.None);

            Assert.False(health.IsAvailable);
            Assert.InRange(stopwatch.Elapsed, TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(10));
            Assert.Equal("The server did not answer within 5 s.", health.Reason);
        }

        [Fact(DisplayName = "Keeps only the refresh token in the token store after sign-in, and sends the password once")]
        public async Task SignIn_Success_StoresRefreshToken()
        {
            FakeHttpHandler handler = new FakeHttpHandler(request => Task.FromResult(FakeHttpHandler.Json(HttpStatusCode.OK, Tokens("access-1", "refresh-1"))));
            InMemoryTokenStore tokens = new InMemoryTokenStore();
            SvitloApiClient client = CreateClient(handler, tokens);

            await client.SignInAsync("alice", "correct horse battery", CancellationToken.None);

            Assert.True(client.IsSignedIn);
            Assert.Equal("refresh-1", tokens.RefreshToken);
            RecordedRequest request = handler.Requests.Single();
            Assert.Equal("/api/v1/auth/sign-in", request.Path);
            Assert.Contains("correct horse battery", request.Body);
        }

        [Fact(DisplayName = "Shows the server's message when sign-in is refused, and stays signed out")]
        public async Task SignIn_Rejected_ThrowsWithServerMessage()
        {
            FakeHttpHandler handler = new FakeHttpHandler(request => Task.FromResult(Problem(HttpStatusCode.Unauthorized, "Login or password is incorrect")));
            SvitloApiClient client = CreateClient(handler, new InMemoryTokenStore());

            ApiRequestException exception = await Assert.ThrowsAsync<ApiRequestException>(
                () => client.SignInAsync("alice", "wrong", CancellationToken.None));

            Assert.Equal("Login or password is incorrect", exception.Message);
            Assert.False(client.IsSignedIn);
        }

        [Fact(DisplayName = "Renews an expired access token once and repeats the request with the new token")]
        public async Task AuthorizedCall_401_RenewsAndRetries()
        {
            FakeHttpHandler handler = new FakeHttpHandler(request =>
            {
                string path = request.RequestUri!.AbsolutePath;
                if (path == "/api/v1/auth/refresh")
                {
                    return Task.FromResult(FakeHttpHandler.Json(HttpStatusCode.OK, Tokens("access-2", "refresh-2")));
                }

                if (path == "/api/v1/auth/sign-in")
                {
                    return Task.FromResult(FakeHttpHandler.Json(HttpStatusCode.OK, Tokens("access-1", "refresh-1")));
                }

                bool fresh = request.Headers.Authorization?.Parameter == "access-2";
                return Task.FromResult(fresh
                    ? FakeHttpHandler.Json(HttpStatusCode.OK, "{\"queue\":\"3.2\"}")
                    : new HttpResponseMessage(HttpStatusCode.Unauthorized));
            });
            InMemoryTokenStore tokens = new InMemoryTokenStore();
            SvitloApiClient client = CreateClient(handler, tokens);
            await client.SignInAsync("alice", "secret password", CancellationToken.None);

            string? queue = await client.GetSelectedQueueAsync(CancellationToken.None);

            Assert.Equal("3.2", queue);
            Assert.Equal("refresh-2", tokens.RefreshToken);
            Assert.Equal(
                new[] { "/api/v1/auth/sign-in", "/api/v1/settings/queue", "/api/v1/auth/refresh", "/api/v1/settings/queue" },
                handler.Requests.Select(request => request.Path));
        }

        [Fact(DisplayName = "Deletes the saved session and reports it expired when the server rejects the refresh token")]
        public async Task AuthorizedCall_RefreshRejected_ExpiresSession()
        {
            FakeHttpHandler handler = new FakeHttpHandler(request =>
            {
                string path = request.RequestUri!.AbsolutePath;
                if (path == "/api/v1/auth/sign-in")
                {
                    return Task.FromResult(FakeHttpHandler.Json(HttpStatusCode.OK, Tokens("access-1", "refresh-1")));
                }

                return Task.FromResult(path == "/api/v1/auth/refresh"
                    ? Problem(HttpStatusCode.Unauthorized, "Session expired – sign in again")
                    : new HttpResponseMessage(HttpStatusCode.Unauthorized));
            });
            InMemoryTokenStore tokens = new InMemoryTokenStore();
            SvitloApiClient client = CreateClient(handler, tokens);
            await client.SignInAsync("alice", "secret password", CancellationToken.None);

            SessionExpiredException exception = await Assert.ThrowsAsync<SessionExpiredException>(
                () => client.GetDatesAsync("1.1", CancellationToken.None));

            Assert.Equal(SessionExpiredException.ExpiredMessage, exception.Message);
            Assert.Null(tokens.RefreshToken);
            Assert.False(client.IsSignedIn);
        }

        [Fact(DisplayName = "Reports the session expired, without a third attempt, when the renewed token is refused too")]
        public async Task AuthorizedCall_RenewedTokenRefused_ExpiresSession()
        {
            FakeHttpHandler handler = new FakeHttpHandler(request =>
            {
                string path = request.RequestUri!.AbsolutePath;
                if (path == "/api/v1/auth/sign-in" || path == "/api/v1/auth/refresh")
                {
                    return Task.FromResult(FakeHttpHandler.Json(HttpStatusCode.OK, Tokens("access-1", "refresh-1")));
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
            });
            InMemoryTokenStore tokens = new InMemoryTokenStore();
            SvitloApiClient client = CreateClient(handler, tokens);
            await client.SignInAsync("alice", "secret password", CancellationToken.None);

            await Assert.ThrowsAsync<SessionExpiredException>(() => client.GetDatesAsync("1.1", CancellationToken.None));

            Assert.Equal(2, handler.Requests.Count(request => request.Path.EndsWith("/dates", StringComparison.Ordinal)));
            Assert.Null(tokens.RefreshToken);
            Assert.False(client.IsSignedIn);
        }

        [Fact(DisplayName = "Stays signed out when sign-out happens while a token renewal is still running")]
        public async Task SignOut_DuringRenewal_StaysSignedOut()
        {
            TaskCompletionSource refreshStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskCompletionSource releaseRefresh = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            FakeHttpHandler handler = new FakeHttpHandler(async request =>
            {
                string path = request.RequestUri!.AbsolutePath;
                if (path == "/api/v1/auth/sign-in")
                {
                    return FakeHttpHandler.Json(HttpStatusCode.OK, Tokens("access-1", "refresh-1"));
                }

                if (path == "/api/v1/auth/refresh")
                {
                    refreshStarted.SetResult();
                    await releaseRefresh.Task;
                    return FakeHttpHandler.Json(HttpStatusCode.OK, Tokens("access-2", "refresh-2"));
                }

                if (path == "/api/v1/auth/sign-out")
                {
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                }

                return request.Headers.Authorization?.Parameter == "access-2"
                    ? FakeHttpHandler.Json(HttpStatusCode.OK, "[]")
                    : new HttpResponseMessage(HttpStatusCode.Unauthorized);
            });
            InMemoryTokenStore tokens = new InMemoryTokenStore();
            SvitloApiClient client = CreateClient(handler, tokens);
            await client.SignInAsync("alice", "secret password", CancellationToken.None);
            Task<IReadOnlyList<DateOnly>> call = client.GetDatesAsync("1.1", CancellationToken.None);
            await refreshStarted.Task;

            Task signOut = client.SignOutAsync(CancellationToken.None);
            releaseRefresh.SetResult();
            await signOut;
            IReadOnlyList<DateOnly> dates = await call;

            Assert.Empty(dates);
            Assert.Null(tokens.RefreshToken);
            Assert.False(client.IsSignedIn);
            Assert.Contains("refresh-2", handler.Requests.Single(request => request.Path == "/api/v1/auth/sign-out").Body);
        }

        [Fact(DisplayName = "Shares one token renewal between requests that are rejected at the same time")]
        public async Task ParallelCalls_401_RenewOnce()
        {
            int refreshes = 0;
            FakeHttpHandler handler = new FakeHttpHandler(async request =>
            {
                string path = request.RequestUri!.AbsolutePath;
                if (path == "/api/v1/auth/refresh")
                {
                    Interlocked.Increment(ref refreshes);
                    await Task.Delay(50);
                    return FakeHttpHandler.Json(HttpStatusCode.OK, Tokens("access-2", "refresh-2"));
                }

                if (path == "/api/v1/auth/sign-in")
                {
                    return FakeHttpHandler.Json(HttpStatusCode.OK, Tokens("access-1", "refresh-1"));
                }

                return request.Headers.Authorization?.Parameter == "access-2"
                    ? FakeHttpHandler.Json(HttpStatusCode.OK, "[]")
                    : new HttpResponseMessage(HttpStatusCode.Unauthorized);
            });
            SvitloApiClient client = CreateClient(handler, new InMemoryTokenStore());
            await client.SignInAsync("alice", "secret password", CancellationToken.None);

            await Task.WhenAll(
                client.GetDatesAsync("1.1", CancellationToken.None),
                client.GetDatesAsync("1.2", CancellationToken.None),
                client.GetDatesAsync("2.1", CancellationToken.None));

            Assert.Equal(1, refreshes);
        }

        [Fact(DisplayName = "Resumes a saved session at startup by exchanging the stored refresh token")]
        public async Task Resume_StoredToken_SignsIn()
        {
            FakeHttpHandler handler = new FakeHttpHandler(request => Task.FromResult(FakeHttpHandler.Json(HttpStatusCode.OK, Tokens("access-9", "refresh-9"))));
            InMemoryTokenStore tokens = new InMemoryTokenStore("refresh-8");
            SvitloApiClient client = CreateClient(handler, tokens);

            ResumeResult result = await client.ResumeSessionAsync(CancellationToken.None);

            Assert.Equal(ResumeResult.Resumed, result);
            Assert.True(client.IsSignedIn);
            Assert.Equal("refresh-9", tokens.RefreshToken);
            Assert.Contains("refresh-8", handler.Requests.Single().Body);
        }

        [Fact(DisplayName = "Makes no request at startup when no session is saved")]
        public async Task Resume_NoToken_ReturnsNoSession()
        {
            FakeHttpHandler handler = new FakeHttpHandler(request => throw new InvalidOperationException("No request expected."));

            ResumeResult result = await CreateClient(handler, new InMemoryTokenStore()).ResumeSessionAsync(CancellationToken.None);

            Assert.Equal(ResumeResult.NoSession, result);
            Assert.Empty(handler.Requests);
        }

        [Fact(DisplayName = "Keeps the saved session when the server cannot be reached at startup")]
        public async Task Resume_ServerUnreachable_KeepsToken()
        {
            FakeHttpHandler handler = new FakeHttpHandler(request => throw new HttpRequestException("Connection refused"));
            InMemoryTokenStore tokens = new InMemoryTokenStore("refresh-8");

            await Assert.ThrowsAsync<ApiUnavailableException>(
                () => CreateClient(handler, tokens).ResumeSessionAsync(CancellationToken.None));

            Assert.Equal("refresh-8", tokens.RefreshToken);
        }

        [Fact(DisplayName = "Reports a 503 from a data call as the server being unavailable, with its reason")]
        public async Task DataCall_503_ThrowsUnavailable()
        {
            FakeHttpHandler handler = new FakeHttpHandler(request => Task.FromResult(request.RequestUri!.AbsolutePath == "/api/v1/auth/sign-in"
                ? FakeHttpHandler.Json(HttpStatusCode.OK, Tokens("access-1", "refresh-1"))
                : Problem(HttpStatusCode.ServiceUnavailable, "Database unavailable")));
            SvitloApiClient client = CreateClient(handler, new InMemoryTokenStore());
            await client.SignInAsync("alice", "secret password", CancellationToken.None);

            ApiUnavailableException exception = await Assert.ThrowsAsync<ApiUnavailableException>(
                () => client.GetDatesAsync("1.1", CancellationToken.None));

            Assert.Equal("Database unavailable", exception.Message);
        }

        [Fact(DisplayName = "Reports a 400 from a data call as a request error with the server's title, not as an outage")]
        public async Task DataCall_400_ThrowsRequestError()
        {
            FakeHttpHandler handler = new FakeHttpHandler(request => Task.FromResult(request.RequestUri!.AbsolutePath == "/api/v1/auth/sign-in"
                ? FakeHttpHandler.Json(HttpStatusCode.OK, Tokens("access-1", "refresh-1"))
                : Problem(HttpStatusCode.BadRequest, "Unknown queue.")));
            SvitloApiClient client = CreateClient(handler, new InMemoryTokenStore());
            await client.SignInAsync("alice", "secret password", CancellationToken.None);

            ApiRequestException exception = await Assert.ThrowsAsync<ApiRequestException>(
                () => client.SetSelectedQueueAsync("1.1", CancellationToken.None));

            Assert.Equal(400, exception.StatusCode);
            Assert.Equal("Unknown queue.", exception.Message);
        }

        [Fact(DisplayName = "Refuses a data call without signing in, and sends no request")]
        public async Task DataCall_NotSignedIn_Throws()
        {
            FakeHttpHandler handler = new FakeHttpHandler(request => throw new InvalidOperationException("No request expected."));

            await Assert.ThrowsAsync<SessionExpiredException>(
                () => CreateClient(handler, new InMemoryTokenStore()).GetDatesAsync("1.1", CancellationToken.None));

            Assert.Empty(handler.Requests);
        }

        [Fact(DisplayName = "Forgets the session locally on sign-out even when the server cannot be reached")]
        public async Task SignOut_ServerUnreachable_StillSignsOut()
        {
            bool signedIn = false;
            FakeHttpHandler handler = new FakeHttpHandler(request =>
            {
                if (!signedIn)
                {
                    signedIn = true;
                    return Task.FromResult(FakeHttpHandler.Json(HttpStatusCode.OK, Tokens("access-1", "refresh-1")));
                }

                throw new HttpRequestException("Connection refused");
            });
            InMemoryTokenStore tokens = new InMemoryTokenStore();
            SvitloApiClient client = CreateClient(handler, tokens);
            await client.SignInAsync("alice", "secret password", CancellationToken.None);

            await client.SignOutAsync(CancellationToken.None);

            Assert.False(client.IsSignedIn);
            Assert.Null(tokens.RefreshToken);
            Assert.Equal("/api/v1/auth/sign-out", handler.Requests.Last().Path);
        }

        [Fact(DisplayName = "Builds the history routes with the queue and an ISO date")]
        public async Task GetVersions_UsesIsoDateRoute()
        {
            FakeHttpHandler handler = new FakeHttpHandler(request => Task.FromResult(request.RequestUri!.AbsolutePath == "/api/v1/auth/sign-in"
                ? FakeHttpHandler.Json(HttpStatusCode.OK, Tokens("access-1", "refresh-1"))
                : FakeHttpHandler.Json(HttpStatusCode.OK, "[]")));
            SvitloApiClient client = CreateClient(handler, new InMemoryTokenStore());
            await client.SignInAsync("alice", "secret password", CancellationToken.None);

            await client.GetVersionsAsync("3.2", new DateOnly(2026, 12, 3), CancellationToken.None);

            Assert.Equal("/api/v1/queues/3.2/dates/2026-12-03/versions", handler.Requests.Last().Path);
            Assert.Equal("access-1", handler.Requests.Last().BearerToken);
        }
    }
}
