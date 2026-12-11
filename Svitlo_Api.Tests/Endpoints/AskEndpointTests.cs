using System.Net;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using Microsoft.AspNetCore.Mvc;
using Svitlo_Api.Endpoints;
using Svitlo_Api.Exceptions;
using Svitlo_Api.Infrastructure;
using Svitlo_Api.Tests.TestInfrastructure;
using Svitlo_Contracts.Ask;
using Svitlo_Core.Helpers;

namespace Svitlo_Api.Tests.Endpoints
{
    public class AskEndpointTests
    {
        [Fact(DisplayName = "Refuses a question without an access token")]
        public async Task Ask_WithoutToken_Returns401()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory { AskModel = new FakeAskModel() })
            {
                HttpResponseMessage response = await factory.CreateClient().PostAskAsync("коли не буде світла?");

                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            }
        }

        [Fact(DisplayName = "Answers 503 with the not-available title when the server has no Anthropic key")]
        public async Task Ask_WithoutKey_Returns503()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = await factory.CreateSignedInClientAsync();

                HttpResponseMessage response = await client.PostAskAsync("коли не буде світла?");

                Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
                ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
                Assert.Equal(AskEventNames.NotAvailableTitle, problem?.Title);
            }
        }

        [Theory(DisplayName = "Rejects an empty, blank or too long question and an unknown queue with 400, without asking Claude")]
        [InlineData("", "1.1")]
        [InlineData("   ", "1.1")]
        [InlineData("TOO_LONG", "1.1")]
        [InlineData("коли?", "9.9")]
        public async Task Ask_InvalidRequest_Returns400(string question, string queue)
        {
            FakeAskModel model = new FakeAskModel();
            using (SvitloApiFactory factory = new SvitloApiFactory { AskModel = model })
            {
                HttpClient client = await factory.CreateSignedInClientAsync();

                HttpResponseMessage response = await client.PostAskAsync(question == "TOO_LONG" ? new string('x', AskRequest.MaxQuestionLength + 1) : question, queue);

                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                Assert.Null(model.LastQuestion);
            }
        }

        [Fact(DisplayName = "Streams the checked query first, then the answer pieces in order, then done")]
        public async Task Ask_Valid_StreamsQueryDeltasAndDone()
        {
            FakeAskModel model = new FakeAskModel();
            using (SvitloApiFactory factory = new SvitloApiFactory { AskModel = model })
            {
                HttpClient client = await factory.CreateSignedInClientAsync();
                await client.SubmitAsync(FixtureJson.Load());

                HttpResponseMessage response = await client.PostAskAsync("  коли не буде світла 3 грудня?  ");
                List<SseItem<string>> events = await response.ReadEventsAsync();

                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
                Assert.Equal(
                    new[] { AskEventNames.Query, AskEventNames.Delta, AskEventNames.Delta, AskEventNames.Done },
                    events.Select(item => item.EventType));
                AskQueryDto query = events[0].Payload<AskQueryDto>();
                Assert.Equal("1.1", query.Queue);
                Assert.Equal(new[] { FixtureJson.Date }, query.Dates);
                Assert.Equal(new[] { "Світла не буде ", "з 08:00 до 11:30." }, events.Skip(1).Take(2).Select(item => item.Payload<AskTextDto>().Text));
                Assert.Equal("{}", events[3].Data);
                Assert.Equal("коли не буде світла 3 грудня?", model.LastQuestion);
            }
        }

        [Fact(DisplayName = "Gives Claude today's Kyiv date, the selected queue and the dates that have data")]
        public async Task Ask_Valid_PassesContextToClaude()
        {
            FakeAskModel model = new FakeAskModel();
            using (SvitloApiFactory factory = new SvitloApiFactory { AskModel = model })
            {
                HttpClient client = await factory.CreateSignedInClientAsync();
                await client.SubmitAsync(FixtureJson.Load());

                await (await client.PostAskAsync("коли?", "1.1")).ReadEventsAsync();

                Assert.NotNull(model.LastContext);
                Assert.Equal(KyivTimeHelper.Today(DateTimeOffset.UtcNow), model.LastContext.Today);
                Assert.Equal("1.1", model.LastContext.SelectedQueue);
                Assert.Contains(FixtureJson.Date, model.LastContext.DatesWithData);
            }
        }

        [Fact(DisplayName = "Sends Claude only the latest version of each date for a question about outages")]
        public async Task Ask_Outages_SendsLatestVersionOnly()
        {
            FakeAskModel model = new FakeAskModel();
            using (SvitloApiFactory factory = new SvitloApiFactory { AskModel = model })
            {
                HttpClient client = await factory.CreateSignedInClientAsync();
                await client.SubmitAsync(FixtureJson.Load());
                await client.SubmitAsync(FixtureJson.WithSlot(FixtureJson.Load(), "GPV1.1", 1, "no"));

                await (await client.PostAskAsync("коли не буде світла?")).ReadEventsAsync();

                Assert.NotNull(model.LastPlan);
                Assert.DoesNotContain("2026-12-03 v1 ", model.LastPlan.Data);
                Assert.Contains("2026-12-03 v2 ", model.LastPlan.Data);
            }
        }

        [Fact(DisplayName = "Sends Claude every version of the date for a question about changes")]
        public async Task Ask_Changes_SendsEveryVersion()
        {
            FakeAskModel model = new FakeAskModel { Draft = new Svitlo_Api.Dto.AskQueryDraft("1.1", new[] { "2026-12-03" }, "", "", "any", "changes", "en") };
            using (SvitloApiFactory factory = new SvitloApiFactory { AskModel = model })
            {
                HttpClient client = await factory.CreateSignedInClientAsync();
                await client.SubmitAsync(FixtureJson.Load());
                await client.SubmitAsync(FixtureJson.WithSlot(FixtureJson.Load(), "GPV1.1", 1, "no"));

                List<SseItem<string>> events = await (await client.PostAskAsync("what changed?")).ReadEventsAsync();

                Assert.NotNull(model.LastPlan);
                Assert.Contains("2026-12-03 v1 ", model.LastPlan.Data);
                Assert.Contains("2026-12-03 v2 ", model.LastPlan.Data);
                Assert.Equal(AskTopic.Changes, events[0].Payload<AskQueryDto>().Topic);
                Assert.Equal("en", events[0].Payload<AskQueryDto>().Language);
            }
        }

        [Fact(DisplayName = "Uses the selected queue and today when Claude returns an unknown queue and no dates")]
        public async Task Ask_InvalidDraft_FallsBackToSelectedQueueAndToday()
        {
            FakeAskModel model = new FakeAskModel { Draft = new Svitlo_Api.Dto.AskQueryDraft("9.9", Array.Empty<string>(), "", "", "x", "y", "fr") };
            using (SvitloApiFactory factory = new SvitloApiFactory { AskModel = model })
            {
                HttpClient client = await factory.CreateSignedInClientAsync();

                List<SseItem<string>> events = await (await client.PostAskAsync("коли?", "3.2")).ReadEventsAsync();

                AskQueryDto query = events[0].Payload<AskQueryDto>();
                Assert.Equal("3.2", query.Queue);
                Assert.Equal(new[] { KyivTimeHelper.Today(DateTimeOffset.UtcNow) }, query.Dates);
                Assert.Contains("no stored schedule", model.LastPlan!.Data);
            }
        }

        [Fact(DisplayName = "Answers 502 when Claude's query is not usable JSON")]
        public async Task Ask_NoDraft_Returns502()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory { AskModel = new FakeAskModel { Draft = null } })
            {
                HttpClient client = await factory.CreateSignedInClientAsync();

                HttpResponseMessage response = await client.PostAskAsync("коли?");

                Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
                Assert.Equal(AskEndpoints.NotUnderstoodTitle, (await response.Content.ReadFromJsonAsync<ProblemDetails>())?.Title);
            }
        }

        [Fact(DisplayName = "Answers 502 with Claude's safe message when step 1 fails or is declined")]
        public async Task Ask_UnderstandFails_Returns502()
        {
            FakeAskModel model = new FakeAskModel { UnderstandFailure = new AskModelException(AskModelException.DeclinedMessage) };
            using (SvitloApiFactory factory = new SvitloApiFactory { AskModel = model })
            {
                HttpClient client = await factory.CreateSignedInClientAsync();

                HttpResponseMessage response = await client.PostAskAsync("коли?");

                Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
                Assert.Equal(AskModelException.DeclinedMessage, (await response.Content.ReadFromJsonAsync<ProblemDetails>())?.Title);
            }
        }

        [Fact(DisplayName = "Keeps the text so far and ends with an error event, not done, when Claude fails part way")]
        public async Task Ask_AnswerFails_EndsWithError()
        {
            FakeAskModel model = new FakeAskModel { AnswerFailure = new AskModelException(AskModelException.UnavailableMessage) };
            using (SvitloApiFactory factory = new SvitloApiFactory { AskModel = model })
            {
                HttpClient client = await factory.CreateSignedInClientAsync();

                List<SseItem<string>> events = await (await client.PostAskAsync("коли?")).ReadEventsAsync();

                Assert.Equal(
                    new[] { AskEventNames.Query, AskEventNames.Delta, AskEventNames.Delta, AskEventNames.Error },
                    events.Select(item => item.EventType));
                Assert.Equal(AskModelException.UnavailableMessage, events[3].Payload<AskErrorDto>().Message);
            }
        }

        [Fact(DisplayName = "Sends a generic error, not the exception text, when the answer fails unexpectedly")]
        public async Task Ask_AnswerThrowsUnexpected_SendsGenericError()
        {
            FakeAskModel model = new FakeAskModel { AnswerFailure = new InvalidOperationException("secret internals") };
            using (SvitloApiFactory factory = new SvitloApiFactory { AskModel = model })
            {
                HttpClient client = await factory.CreateSignedInClientAsync();

                List<SseItem<string>> events = await (await client.PostAskAsync("коли?")).ReadEventsAsync();

                Assert.Equal(AskEventNames.Error, events[^1].EventType);
                Assert.DoesNotContain("secret internals", events[^1].Data);
            }
        }

        [Fact(DisplayName = "Cancels the Claude request when the client stops reading the answer")]
        public async Task Ask_ClientCancels_CancelsClaudeRequest()
        {
            FakeAskModel model = new FakeAskModel { WaitAfterAnswer = true };
            using (SvitloApiFactory factory = new SvitloApiFactory { AskModel = model })
            {
                HttpClient client = await factory.CreateSignedInClientAsync();
                using (CancellationTokenSource cancellation = new CancellationTokenSource())
                {
                    HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/ask")
                    {
                        Content = JsonContent.Create(new AskRequest("коли?", "1.1")),
                    };
                    HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation.Token);
                    Stream stream = await response.Content.ReadAsStreamAsync(cancellation.Token);
                    IAsyncEnumerator<SseItem<string>> events = SseParser.Create(stream).EnumerateAsync(cancellation.Token).GetAsyncEnumerator();
                    Assert.True(await events.MoveNextAsync());

                    cancellation.Cancel();
                    response.Dispose();

                    Task finished = await Task.WhenAny(model.AnswerCancelled.Task, Task.Delay(TimeSpan.FromSeconds(10)));
                    Assert.Same(model.AnswerCancelled.Task, finished);
                }
            }
        }

        [Fact(DisplayName = "Answers the sixth question from one account within a minute with 429")]
        public async Task Ask_SixthInMinute_Returns429()
        {
            Dictionary<string, string?> settings = new Dictionary<string, string?> { { "RateLimits:AskPerMinute", "5" } };
            using (SvitloApiFactory factory = SvitloApiFactory.WithSettings(settings))
            {
                factory.AskModel = new FakeAskModel();
                HttpClient client = await factory.CreateSignedInClientAsync();
                for (int count = 0; count < 5; count++)
                {
                    await (await client.PostAskAsync("коли?")).ReadEventsAsync();
                }

                HttpResponseMessage sixth = await client.PostAskAsync("коли?");

                Assert.Equal(HttpStatusCode.TooManyRequests, sixth.StatusCode);
                Assert.Equal(RateLimitPolicies.TooManyRequestsTitle, (await sixth.Content.ReadFromJsonAsync<ProblemDetails>())?.Title);
            }
        }

        [Fact(DisplayName = "Answers 429 with the daily-limit title when an account used up its questions for the day, without asking Claude")]
        public async Task Ask_DailyLimit_Returns429()
        {
            Dictionary<string, string?> settings = new Dictionary<string, string?> { { "RateLimits:AskPerAccountPerDay", "2" } };
            using (SvitloApiFactory factory = SvitloApiFactory.WithSettings(settings))
            {
                FakeAskModel model = new FakeAskModel();
                factory.AskModel = model;
                HttpClient client = await factory.CreateSignedInClientAsync();
                HttpClient other = await factory.CreateSignedInClientAsync();
                await (await client.PostAskAsync("перше?")).ReadEventsAsync();
                await (await client.PostAskAsync("друге?")).ReadEventsAsync();

                HttpResponseMessage third = await client.PostAskAsync("третє?");
                string? lastAsked = model.LastQuestion;
                HttpResponseMessage otherAccount = await other.PostAskAsync("інше?");

                Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
                Assert.Equal(AskEndpoints.DailyLimitTitle, (await third.Content.ReadFromJsonAsync<ProblemDetails>())?.Title);
                Assert.Equal("друге?", lastAsked);
                Assert.Equal(HttpStatusCode.OK, otherAccount.StatusCode);
            }
        }

        [Fact(DisplayName = "Counts an accepted question against the daily cap even when Claude then fails")]
        public async Task Ask_FailedQuestion_StillCounts()
        {
            Dictionary<string, string?> settings = new Dictionary<string, string?> { { "RateLimits:AskPerAccountPerDay", "1" } };
            using (SvitloApiFactory factory = SvitloApiFactory.WithSettings(settings))
            {
                factory.AskModel = new FakeAskModel { UnderstandFailure = new AskModelException(AskModelException.UnavailableMessage) };
                HttpClient client = await factory.CreateSignedInClientAsync();

                HttpResponseMessage failed = await client.PostAskAsync("перше?");
                HttpResponseMessage next = await client.PostAskAsync("друге?");

                Assert.Equal(HttpStatusCode.BadGateway, failed.StatusCode);
                Assert.Equal(HttpStatusCode.TooManyRequests, next.StatusCode);
                Assert.Equal(AskEndpoints.DailyLimitTitle, (await next.Content.ReadFromJsonAsync<ProblemDetails>())?.Title);
            }
        }

        [Fact(DisplayName = "Answers 429 with the server's daily-limit title when all accounts together used up today's questions")]
        public async Task Ask_ServerDailyLimit_Returns429()
        {
            Dictionary<string, string?> settings = new Dictionary<string, string?> { { "RateLimits:AskServerPerDay", "1" } };
            using (SvitloApiFactory factory = SvitloApiFactory.WithSettings(settings))
            {
                factory.AskModel = new FakeAskModel();
                HttpClient first = await factory.CreateSignedInClientAsync();
                HttpClient second = await factory.CreateSignedInClientAsync();
                await (await first.PostAskAsync("коли?")).ReadEventsAsync();

                HttpResponseMessage refused = await second.PostAskAsync("коли?");

                Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
                Assert.Equal(AskEndpoints.ServerDailyLimitTitle, (await refused.Content.ReadFromJsonAsync<ProblemDetails>())?.Title);
            }
        }

        [Fact(DisplayName = "Answers 429 with the server-busy title when all accounts together used up this minute's questions")]
        public async Task Ask_ServerLimit_Returns429ForAnyAccount()
        {
            Dictionary<string, string?> settings = new Dictionary<string, string?> { { "RateLimits:AskServerPerMinute", "2" } };
            using (SvitloApiFactory factory = SvitloApiFactory.WithSettings(settings))
            {
                factory.AskModel = new FakeAskModel();
                HttpClient first = await factory.CreateSignedInClientAsync();
                HttpClient second = await factory.CreateSignedInClientAsync();
                HttpClient third = await factory.CreateSignedInClientAsync();
                await (await first.PostAskAsync("коли?")).ReadEventsAsync();
                await (await second.PostAskAsync("коли?")).ReadEventsAsync();

                HttpResponseMessage refused = await third.PostAskAsync("коли?");

                Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
                Assert.Equal(AskEndpoints.ServerBusyTitle, (await refused.Content.ReadFromJsonAsync<ProblemDetails>())?.Title);
            }
        }
    }
}
