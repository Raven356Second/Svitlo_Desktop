namespace Svitlo_Api.Dto
{
    /// <summary>Rate limits from the <c>RateLimits</c> section (Q25, Q27, FR-32).</summary>
    public sealed class RequestLimitsOptions
    {
        /// <summary>The largest accepted request body, 1 MB (A11).</summary>
        public const int MaxBodyBytes = 1024 * 1024;

        public int SubmitPerMinute { get; set; } = 6;

        public int SignInPerMinute { get; set; } = 10;

        public int RegisterPerHour { get; set; } = 5;

        /// <summary>Ask questions per account per minute (FR-32).</summary>
        public int AskPerMinute { get; set; } = 5;

        /// <summary>Ask questions per day per account (FR-32).</summary>
        public int AskPerAccountPerDay { get; set; } = 50;

        /// <summary>Ask questions per minute for all accounts together, to cap Anthropic spending (FR-32).</summary>
        public int AskServerPerMinute { get; set; } = 20;

        /// <summary>Ask questions per Kyiv day for all accounts together: the hard cap on daily Anthropic spending (FR-32).</summary>
        public int AskServerPerDay { get; set; } = 500;
    }
}
