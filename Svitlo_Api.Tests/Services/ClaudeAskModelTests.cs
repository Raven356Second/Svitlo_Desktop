using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Svitlo_Api.Dto;
using Svitlo_Api.Exceptions;
using Svitlo_Api.Services;
using Svitlo_Api.Tests.TestInfrastructure;
using Svitlo_Contracts.Ask;

namespace Svitlo_Api.Tests.Services
{
    public class ClaudeAskModelTests
    {
        private const string TestKey = "test-key-not-real";

        private static readonly AskContext Context = new AskContext(new DateOnly(2026, 12, 11), "3.1", new[] { new DateOnly(2026, 12, 11) });

        private static readonly AskPlan Plan = new AskPlan(
            new AskQueryDto("3.1", new[] { new DateOnly(2026, 12, 11) }, 36, 48, AskOutageKind.Any, AskTopic.Outages, "en"),
            "2026-12-11 v1 (recorded 08:05): 18:00–19:00 Definite\n",
            new DateOnly(2026, 12, 11));

        [Fact(DisplayName = "Is not configured, and so never calls Anthropic, without an API key")]
        public void IsConfigured_WithoutKey_IsFalse()
        {
            ClaudeAskModel model = new ClaudeAskModel(Options.Create(new AnthropicOptions()), NullLogger<ClaudeAskModel>.Instance);

            Assert.False(model.IsConfigured);
        }

        [Fact(DisplayName = "Asks for the query with structured output, low effort, adaptive thinking and the default refusal fallback")]
        public async Task Understand_SendsStructuredOutputRequest()
        {
            CannedAnthropicHandler handler = CannedAnthropicHandler.Message(
                "{\"queue\":\"3.1\",\"dates\":[\"2026-12-12\"],\"fromTime\":\"18:00\",\"toTime\":\"24:00\",\"kind\":\"any\",\"topic\":\"outages\",\"language\":\"uk\"}");
            ClaudeAskModel model = CreateModel(handler);

            AskQueryDraft? draft = await model.UnderstandAsync("коли ввечері не буде світла?", Context, CancellationToken.None);

            Assert.NotNull(draft);
            Assert.Equal("3.1", draft.Queue);
            Assert.Equal(new[] { "2026-12-12" }, draft.Dates);
            Assert.Equal("18:00", draft.FromTime);
            JsonElement body = handler.LastBody!.Value;
            Assert.Equal("claude-opus-5-5", body.GetProperty("model").GetString());
            Assert.Equal("adaptive", body.GetProperty("thinking").GetProperty("type").GetString());
            Assert.Equal("low", body.GetProperty("output_config").GetProperty("effort").GetString());
            Assert.Equal("json_schema", body.GetProperty("output_config").GetProperty("format").GetProperty("type").GetString());
            Assert.False(body.GetProperty("output_config").GetProperty("format").GetProperty("schema").GetProperty("additionalProperties").GetBoolean());
            Assert.Equal("default", body.GetProperty("fallbacks").GetString());
            Assert.Contains("2026-12-11", body.GetProperty("system").GetString());
            Assert.Contains("server-side-fallback-2026-07-01", string.Join(",", handler.LastRequest!.Headers.GetValues("anthropic-beta")));
        }

        [Fact(DisplayName = "Returns null when Claude's query is not valid JSON")]
        public async Task Understand_InvalidJson_ReturnsNull()
        {
            ClaudeAskModel model = CreateModel(CannedAnthropicHandler.Message("not json"));

            Assert.Null(await model.UnderstandAsync("коли?", Context, CancellationToken.None));
        }

        [Fact(DisplayName = "Reports a refusal in step 1 as declined")]
        public async Task Understand_Refusal_ThrowsDeclined()
        {
            ClaudeAskModel model = CreateModel(CannedAnthropicHandler.Message(string.Empty, "refusal"));

            AskModelException exception = await Assert.ThrowsAsync<AskModelException>(
                () => model.UnderstandAsync("коли?", Context, CancellationToken.None));

            Assert.Equal(AskModelException.DeclinedMessage, exception.Message);
        }

        [Theory(DisplayName = "Reports an Anthropic error in step 1 as unavailable, without its text")]
        [InlineData(HttpStatusCode.Unauthorized)]
        [InlineData(HttpStatusCode.InternalServerError)]
        [InlineData(HttpStatusCode.TooManyRequests)]
        public async Task Understand_ApiError_ThrowsUnavailable(HttpStatusCode status)
        {
            ClaudeAskModel model = CreateModel(CannedAnthropicHandler.Error(status));

            AskModelException exception = await Assert.ThrowsAsync<AskModelException>(
                () => model.UnderstandAsync("коли?", Context, CancellationToken.None));

            Assert.Equal(AskModelException.UnavailableMessage, exception.Message);
        }

        [Fact(DisplayName = "Reports a time-out of the Claude request in step 1 as unavailable, not as a cancellation")]
        public async Task Understand_TimedOut_ThrowsUnavailable()
        {
            CannedAnthropicHandler handler = new CannedAnthropicHandler(HttpStatusCode.OK, "{}", "application/json") { TimesOut = true };
            ClaudeAskModel model = CreateModel(handler);

            AskModelException exception = await Assert.ThrowsAsync<AskModelException>(
                () => model.UnderstandAsync("коли?", Context, CancellationToken.None));

            Assert.Equal(AskModelException.UnavailableMessage, exception.Message);
        }

        [Fact(DisplayName = "Streams the answer text pieces from a streaming request with medium effort in the query's language")]
        public async Task Answer_StreamsTextDeltas()
        {
            CannedAnthropicHandler handler = CannedAnthropicHandler.Stream(new[] { "No power ", "18:00–19:00." });
            ClaudeAskModel model = CreateModel(handler);

            List<string> parts = new List<string>();
            await foreach (string part in model.AnswerAsync("when is there no power?", Plan, CancellationToken.None))
            {
                parts.Add(part);
            }

            Assert.Equal(new[] { "No power ", "18:00–19:00." }, parts);
            JsonElement body = handler.LastBody!.Value;
            Assert.True(body.GetProperty("stream").GetBoolean());
            Assert.Equal("medium", body.GetProperty("output_config").GetProperty("effort").GetString());
            Assert.Equal("default", body.GetProperty("fallbacks").GetString());
            Assert.Contains("Answer in English.", body.GetProperty("system").GetString());
            string userText = body.GetProperty("messages")[0].GetProperty("content").GetString()!;
            Assert.Contains(Plan.Data, userText);
            Assert.EndsWith("when is there no power?", userText);
        }

        [Fact(DisplayName = "Reports a refusal at the end of the stream as declined, after the text so far")]
        public async Task Answer_Refusal_ThrowsDeclinedAfterText()
        {
            ClaudeAskModel model = CreateModel(CannedAnthropicHandler.Stream(new[] { "Partial" }, "refusal"));
            List<string> parts = new List<string>();

            AskModelException exception = await Assert.ThrowsAsync<AskModelException>(async () =>
            {
                await foreach (string part in model.AnswerAsync("when?", Plan, CancellationToken.None))
                {
                    parts.Add(part);
                }
            });

            Assert.Equal(AskModelException.DeclinedMessage, exception.Message);
            Assert.Equal(new[] { "Partial" }, parts);
        }

        [Fact(DisplayName = "Reports an Anthropic error in the streaming request as unavailable")]
        public async Task Answer_ApiError_ThrowsUnavailable()
        {
            ClaudeAskModel model = CreateModel(CannedAnthropicHandler.Error(HttpStatusCode.InternalServerError));

            AskModelException exception = await Assert.ThrowsAsync<AskModelException>(async () =>
            {
                await foreach (string part in model.AnswerAsync("when?", Plan, CancellationToken.None))
                {
                    Assert.Fail("No text was expected, got: " + part);
                }
            });

            Assert.Equal(AskModelException.UnavailableMessage, exception.Message);
        }

        [Fact(DisplayName = "Reports a time-out of the streaming request as unavailable, not as a cancellation")]
        public async Task Answer_TimedOut_ThrowsUnavailable()
        {
            CannedAnthropicHandler handler = new CannedAnthropicHandler(HttpStatusCode.OK, string.Empty, "text/event-stream") { TimesOut = true };
            ClaudeAskModel model = CreateModel(handler);

            AskModelException exception = await Assert.ThrowsAsync<AskModelException>(async () =>
            {
                await foreach (string part in model.AnswerAsync("when?", Plan, CancellationToken.None))
                {
                    Assert.Fail("No text was expected, got: " + part);
                }
            });

            Assert.Equal(AskModelException.UnavailableMessage, exception.Message);
        }

        private static ClaudeAskModel CreateModel(CannedAnthropicHandler handler)
        {
            AnthropicOptions options = new AnthropicOptions { ApiKey = TestKey };
            return new ClaudeAskModel(Options.Create(options), NullLogger<ClaudeAskModel>.Instance, new HttpClient(handler));
        }
    }
}
