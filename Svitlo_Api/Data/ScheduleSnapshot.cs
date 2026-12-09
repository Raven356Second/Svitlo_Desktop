namespace Svitlo_Api.Data
{
    /// <summary>One saved version of a queue's schedule for a date (FR-9). Versions are shared by all accounts.</summary>
    public class ScheduleSnapshot
    {
        public long Id { get; set; }

        public string Queue { get; set; } = string.Empty;

        /// <summary>The schedule date in Europe/Kyiv.</summary>
        public DateOnly ScheduleDate { get; set; }

        /// <summary>1 for the first version of a queue and date, then latest + 1. Unique per queue and date.</summary>
        public int Version { get; set; }

        /// <summary>Set by the database server at insert.</summary>
        public DateTime RecordedAtUtc { get; set; }

        /// <summary>When the submitting client read the page.</summary>
        public DateTime FetchedAtUtc { get; set; }

        /// <summary>The site's <c>update</c> time, Europe/Kyiv wall-clock time.</summary>
        public DateTime? SiteUpdatedAt { get; set; }

        /// <summary>The FR-9 content hash of the intervals.</summary>
        public string ContentHash { get; set; } = string.Empty;

        /// <summary>The submitting account, from the access token. Null if the account was ever deleted (Q28).</summary>
        public Guid? CreatedByUserId { get; set; }

        public List<SnapshotInterval> Intervals { get; set; } = new List<SnapshotInterval>();
    }
}
