namespace Svitlo_Contracts.Ask
{
    /// <summary>The server-sent event types of <c>POST /api/v1/ask</c> (FR-32).</summary>
    public static class AskEventNames
    {
        /// <summary>The checked query, an <see cref="AskQueryDto"/>. Sent once, first.</summary>
        public const string Query = "query";

        /// <summary>A piece of the answer, an <see cref="AskTextDto"/>.</summary>
        public const string Delta = "delta";

        /// <summary>The answer stopped early, an <see cref="AskErrorDto"/>. The stream ends after it.</summary>
        public const string Error = "error";

        /// <summary>The normal end, with an empty JSON object.</summary>
        public const string Done = "done";

        /// <summary>The problem-details title of the 503 sent when the server has no Anthropic key.</summary>
        public const string NotAvailableTitle = "Ask is not available on this server.";
    }
}
