using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Svitlo_Contracts.Ask;
using Svitlo_Desktop.Dto;
using Svitlo_Desktop.Exceptions;
using Svitlo_Desktop.Services;
using Svitlo_Desktop.Tests.TestDoubles;

namespace Svitlo_Desktop.Tests.Services
{
    public class SvitloApiClientAskTests
    {
        private const string QueryEvent = "event: query\ndata: {\"queue\":\"3.1\",\"dates\":[\"2026-12-12\"],\"fromCell\":36,\"toCell\":48,\"kind\":\"Any\",\"topic\":\"Outages\",\"language\":\"uk\"}\n\n";

        private static readonly Uri BaseUrl = new Uri("https://svitlo.test/");

        [Fact(DisplayName = "Posts the question and queue with the access token and streams the understood query, then the text, until done")]
        public async Task Ask_Stream_YieldsEventsUntilDone()
        {
            string body = QueryEvent
                + "event: delta\ndata: {\"text\":\"Світла не буде \"}\n\n"
                + "event: delta\ndata: {\"text\":\"з 18:00.\"}\n\n"
                + "event: done\ndata: {}\n\n"
                + "event: delta\ndata: {\"text\":\"after done\"}\n\n";
            FakeHttpHandler handler = SignedInHandler(request => Task.FromResult(EventStream(body)));
            SvitloApiClient client = await SignInAsync(handler);

            List<AskStreamEvent> events = await ReadAllAsync(client, "коли?");

            AskUnderstood understood = Assert.IsType<AskUnderstood>(events[0]);
            Assert.Equal("3.1", understood.Query.Queue);
            Assert.Equal(new[] { new DateOnly(2026, 12, 12) }, understood.Query.Dates);
            Assert.Equal(36, understood.Query.FromCell);
            Assert.Equal(new[] { "Світла не буде ", "з 18:00." }, events.Skip(1).Cast<AskText>().Select(text => text.Text));
            Assert.Equal(3, events.Count);
            RecordedRequest ask = handler.Requests.Last();
            Assert.Equal("/api/v1/ask", ask.Path);
            Assert.Equal("access-1", ask.BearerToken);
            AskRequest? sent = JsonSerializer.Deserialize<AskRequest>(ask.Body!, JsonSerializerOptions.Web);
            Assert.Equal(new AskRequest("коли?", "3.1"), sent);
        }

        [Fact(DisplayName = "Ends with the server's error message and nothing after an error event")]
        public async Task Ask_ErrorEvent_EndsWithFailure()
        {
            string body = QueryEvent
                + "event: delta\ndata: {\"text\":\"Partial\"}\n\n"
                + "event: error\ndata: {\"message\":\"Claude declined to answer.\"}\n\n"
                + "event: delta\ndata: {\"text\":\"ignored\"}\n\n";
            SvitloApiClient client = await SignInAsync(SignedInHandler(request => Task.FromResult(EventStream(body))));

            List<AskStreamEvent> events = await ReadAllAsync(client, "коли?");

            Assert.Equal(3, events.Count);
            Assert.Equal("Claude declined to answer.", Assert.IsType<AskFailed>(events[^1]).Message);
        }

        [Fact(DisplayName = "Ends with a failure when the stream stops before done")]
        public async Task Ask_StreamEndsEarly_EndsWithFailure()
        {
            SvitloApiClient client = await SignInAsync(SignedInHandler(request => Task.FromResult(EventStream(QueryEvent))));

            List<AskStreamEvent> events = await ReadAllAsync(client, "коли?");

            Assert.IsType<AskUnderstood>(events[0]);
            Assert.Contains("ended before the answer was complete", Assert.IsType<AskFailed>(events[^1]).Message);
        }

        [Fact(DisplayName = "Ends with a failure, instead of throwing, when an event cannot be read")]
        public async Task Ask_UnreadableEvent_EndsWithFailure()
        {
            string body = QueryEvent + "event: delta\ndata: not json\n\n";
            SvitloApiClient client = await SignInAsync(SignedInHandler(request => Task.FromResult(EventStream(body))));

            List<AskStreamEvent> events = await ReadAllAsync(client, "коли?");

            Assert.Equal(2, events.Count);
            Assert.Contains("cannot read", Assert.IsType<AskFailed>(events[^1]).Message);
        }

        [Fact(DisplayName = "Reports that Ask is not available, not that the server is down, for the no-key 503")]
        public async Task Ask_NoKey503_ThrowsAskUnavailable()
        {
            SvitloApiClient client = await SignInAsync(SignedInHandler(request =>
                Task.FromResult(ApiResponses.Problem(HttpStatusCode.ServiceUnavailable, AskEventNames.NotAvailableTitle))));

            AskUnavailableException exception = await Assert.ThrowsAsync<AskUnavailableException>(() => ReadAllAsync(client, "коли?"));

            Assert.Equal(AskEventNames.NotAvailableTitle, exception.Message);
        }

        [Fact(DisplayName = "Reports any other 503 as the server being unavailable")]
        public async Task Ask_Other503_ThrowsApiUnavailable()
        {
            SvitloApiClient client = await SignInAsync(SignedInHandler(request =>
                Task.FromResult(ApiResponses.Problem(HttpStatusCode.ServiceUnavailable, "Database unavailable"))));

            await Assert.ThrowsAsync<ApiUnavailableException>(() => ReadAllAsync(client, "коли?"));
        }

        [Fact(DisplayName = "Reports a 429 as a request error with its status code")]
        public async Task Ask_429_ThrowsRequestError()
        {
            SvitloApiClient client = await SignInAsync(SignedInHandler(request =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests))));

            ApiRequestException exception = await Assert.ThrowsAsync<ApiRequestException>(() => ReadAllAsync(client, "коли?"));

            Assert.Equal(429, exception.StatusCode);
        }

        [Fact(DisplayName = "Renews an expired access token once and asks again with the new token")]
        public async Task Ask_401_RenewsAndRetries()
        {
            FakeHttpHandler handler = SignedInHandler(request => Task.FromResult(request.Headers.Authorization?.Parameter == "access-2"
                ? EventStream(QueryEvent + "event: done\ndata: {}\n\n")
                : new HttpResponseMessage(HttpStatusCode.Unauthorized)));
            SvitloApiClient client = await SignInAsync(handler);

            List<AskStreamEvent> events = await ReadAllAsync(client, "коли?");

            Assert.IsType<AskUnderstood>(Assert.Single(events));
            Assert.Equal(
                new[] { "/api/v1/auth/sign-in", "/api/v1/ask", "/api/v1/auth/refresh", "/api/v1/ask" },
                handler.Requests.Select(request => request.Path));
        }

        [Fact(DisplayName = "Ends with a time-out failure when the whole answer takes longer than the Ask timeout")]
        public async Task Ask_SlowAnswer_EndsWithTimeout()
        {
            FakeHttpHandler handler = SignedInHandler(request => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = Sse(new StreamContent(new HangingStream(QueryEvent))),
            }));
            SvitloApiClient client = await SignInAsync(handler, TimeSpan.FromMilliseconds(300));

            List<AskStreamEvent> events = await ReadAllAsync(client, "коли?");

            Assert.IsType<AskUnderstood>(events[0]);
            Assert.Contains("took longer than", Assert.IsType<AskFailed>(events[^1]).Message);
        }

        [Fact(DisplayName = "Ends with a time-out failure, instead of throwing, when the server sends no headers within the Ask timeout")]
        public async Task Ask_NoHeaders_EndsWithTimeout()
        {
            FakeHttpHandler handler = SignedInHandler(async (request, cancellationToken) =>
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK);
            });
            SvitloApiClient client = await SignInAsync(handler, TimeSpan.FromMilliseconds(300));

            List<AskStreamEvent> events = await ReadAllAsync(client, "коли?");

            Assert.Contains("took longer than", Assert.IsType<AskFailed>(Assert.Single(events)).Message);
        }

        [Fact(DisplayName = "Stops with a cancellation, not a failure, when the caller cancels")]
        public async Task Ask_CallerCancels_ThrowsCanceled()
        {
            FakeHttpHandler handler = SignedInHandler(request => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = Sse(new StreamContent(new HangingStream(QueryEvent))),
            }));
            SvitloApiClient client = await SignInAsync(handler);
            using (CancellationTokenSource cancellation = new CancellationTokenSource())
            {
                List<AskStreamEvent> events = new List<AskStreamEvent>();

                await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
                {
                    await foreach (AskStreamEvent streamEvent in client.AskAsync("коли?", "3.1", cancellation.Token))
                    {
                        events.Add(streamEvent);
                        cancellation.Cancel();
                    }
                });

                Assert.IsType<AskUnderstood>(Assert.Single(events));
            }
        }

        private static FakeHttpHandler SignedInHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> ask)
        {
            return SignedInHandler((request, cancellationToken) => ask(request));
        }

        private static FakeHttpHandler SignedInHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> ask)
        {
            return new FakeHttpHandler((request, cancellationToken) =>
            {
                string path = request.RequestUri!.AbsolutePath;
                if (path == "/api/v1/auth/sign-in")
                {
                    return Task.FromResult(FakeHttpHandler.Json(HttpStatusCode.OK, ApiResponses.Tokens("access-1", "refresh-1")));
                }

                if (path == "/api/v1/auth/refresh")
                {
                    return Task.FromResult(FakeHttpHandler.Json(HttpStatusCode.OK, ApiResponses.Tokens("access-2", "refresh-2")));
                }

                return ask(request, cancellationToken);
            });
        }

        private static async Task<SvitloApiClient> SignInAsync(FakeHttpHandler handler, TimeSpan? askTimeout = null)
        {
            ApiSettings settings = new ApiSettings(BaseUrl, TimeSpan.FromSeconds(15), askTimeout ?? TimeSpan.FromSeconds(30));
            SvitloApiClient client = new SvitloApiClient(new FakeHttpClientFactory(handler), settings, new InMemoryTokenStore(), NullLogger<SvitloApiClient>.Instance);
            await client.SignInAsync("alice", "secret password", CancellationToken.None);
            return client;
        }

        private static async Task<List<AskStreamEvent>> ReadAllAsync(SvitloApiClient client, string question)
        {
            List<AskStreamEvent> events = new List<AskStreamEvent>();
            await foreach (AskStreamEvent streamEvent in client.AskAsync(question, "3.1", CancellationToken.None))
            {
                events.Add(streamEvent);
            }

            return events;
        }

        private static HttpResponseMessage EventStream(string body)
        {
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = Sse(new StringContent(body, Encoding.UTF8)) };
        }

        private static HttpContent Sse(HttpContent content)
        {
            content.Headers.ContentType = new MediaTypeHeaderValue("text/event-stream");
            return content;
        }
    }
}
