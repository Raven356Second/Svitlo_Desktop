namespace Svitlo_Api.Services
{
    /// <summary>Rate limits from the <c>RateLimits</c> section (Q25, Q27).</summary>
    public sealed class RequestLimitsOptions
    {
        /// <summary>The largest accepted request body, 1 MB (A11).</summary>
        public const int MaxBodyBytes = 1024 * 1024;

        public int SubmitPerMinute { get; set; } = 6;

        public int SignInPerMinute { get; set; } = 10;

        public int RegisterPerHour { get; set; } = 5;
    }
}
