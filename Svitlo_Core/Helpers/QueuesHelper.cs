namespace Svitlo_Core.Helpers
{
    /// <summary>
    /// The power queues (GPV groups) published by DTEK Kyiv Region.
    /// </summary>
    public static class QueuesHelper
    {
        private const string SiteKeyPrefix = "GPV";

        /// <summary>
        /// All queues, in display order.
        /// </summary>
        public static IReadOnlyList<string> All { get; } = new[]
        {
            "1.1", "1.2", "2.1", "2.2", "3.1", "3.2", "4.1", "4.2", "5.1", "5.2", "6.1", "6.2",
        };

        /// <summary>
        /// Returns true when the value is one of the known queues, for example "3.2".
        /// </summary>
        public static bool IsValid(string? queue)
        {
            return queue != null && All.Contains(queue, StringComparer.Ordinal);
        }

        /// <summary>
        /// Converts a key used in the site's data, for example "GPV3.2", to a queue such as "3.2".
        /// Returns null when the key is not a known queue.
        /// </summary>
        public static string? FromSiteKey(string siteKey)
        {
            ArgumentNullException.ThrowIfNull(siteKey);
            if (!siteKey.StartsWith(SiteKeyPrefix, StringComparison.Ordinal))
            {
                return null;
            }

            string queue = siteKey.Substring(SiteKeyPrefix.Length);
            if (!IsValid(queue))
            {
                return null;
            }

            return queue;
        }
    }
}
