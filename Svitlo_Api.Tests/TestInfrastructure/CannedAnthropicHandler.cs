using System.Net;
using System.Text;
using System.Text.Json;

namespace Svitlo_Api.Tests.TestInfrastructure
{
    /// <summary>Stands in for the Anthropic API: records each request and answers with a canned response.</summary>
    public sealed class CannedAnthropicHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;
        private readonly string _mediaType;

        public CannedAnthropicHandler(HttpStatusCode status, string body, string mediaType)
        {
            _status = status;
            _body = body;
            _mediaType = mediaType;
        }

        /// <summary>When set, every request fails as an HTTP time-out does: a <see cref="TaskCanceledException"/> the caller did not ask for.</summary>
        public bool TimesOut { get; init; }

        public JsonElement? LastBody { get; private set; }

        public HttpRequestMessage? LastRequest { get; private set; }

        /// <summary>A non-streaming message whose only text block is <paramref name="text"/>.</summary>
        public static CannedAnthropicHandler Message(string text, string stopReason = "end_turn")
        {
            string body = JsonSerializer.Serialize(new
            {
                id = "msg_test",
                type = "message",
                role = "assistant",
                model = "claude-opus-5-5",
                content = new[] { new { type = "text", text } },
                stop_reason = stopReason,
                stop_sequence = (string?)null,
                usage = new { input_tokens = 10, output_tokens = 5 },
            });
            return new CannedAnthropicHandler(HttpStatusCode.OK, body, "application/json");
        }

        /// <summary>A streamed message with one text block made of <paramref name="parts"/>.</summary>
        public static CannedAnthropicHandler Stream(IReadOnlyList<string> parts, string stopReason = "end_turn")
        {
            StringBuilder body = new StringBuilder();
            AppendEvent(body, "message_start", new
            {
                type = "message_start",
                message = new
                {
                    id = "msg_test",
                    type = "message",
                    role = "assistant",
                    model = "claude-opus-5-5",
                    content = Array.Empty<object>(),
                    stop_reason = (string?)null,
                    stop_sequence = (string?)null,
                    usage = new { input_tokens = 10, output_tokens = 1 },
                },
            });
            AppendEvent(body, "content_block_start", new { type = "content_block_start", index = 0, content_block = new { type = "text", text = string.Empty } });
            foreach (string part in parts)
            {
                AppendEvent(body, "content_block_delta", new { type = "content_block_delta", index = 0, delta = new { type = "text_delta", text = part } });
            }

            AppendEvent(body, "content_block_stop", new { type = "content_block_stop", index = 0 });
            AppendEvent(body, "message_delta", new
            {
                type = "message_delta",
                delta = new { stop_reason = stopReason, stop_sequence = (string?)null },
                usage = new { output_tokens = 7 },
            });
            AppendEvent(body, "message_stop", new { type = "message_stop" });
            return new CannedAnthropicHandler(HttpStatusCode.OK, body.ToString(), "text/event-stream");
        }

        /// <summary>An Anthropic error response.</summary>
        public static CannedAnthropicHandler Error(HttpStatusCode status)
        {
            string body = JsonSerializer.Serialize(new { type = "error", error = new { type = "api_error", message = "test failure" } });
            return new CannedAnthropicHandler(status, body, "application/json");
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            if (request.Content != null)
            {
                LastBody = JsonDocument.Parse(await request.Content.ReadAsStringAsync(cancellationToken)).RootElement.Clone();
            }

            if (TimesOut)
            {
                throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout.", new TimeoutException());
            }

            return new HttpResponseMessage(_status) { Content = new StringContent(_body, Encoding.UTF8, _mediaType) };
        }

        private static void AppendEvent(StringBuilder body, string type, object payload)
        {
            body.Append("event: ").Append(type).Append('\n')
                .Append("data: ").Append(JsonSerializer.Serialize(payload)).Append("\n\n");
        }
    }
}
