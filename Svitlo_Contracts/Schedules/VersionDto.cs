namespace Svitlo_Contracts.Schedules
{
    /// <summary>One saved version with its intervals (FR-12, FR-14).</summary>
    public sealed record VersionDto(
        string Queue,
        DateOnly ScheduleDate,
        int Version,
        DateTimeOffset RecordedAtUtc,
        DateTimeOffset FetchedAtUtc,
        DateTime? SiteUpdatedAt,
        IReadOnlyList<IntervalDto> Intervals);
}
