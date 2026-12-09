namespace Svitlo_Contracts.Schedules
{
    /// <summary>One saved version of a queue's schedule for a date, without its intervals (FR-13).</summary>
    /// <param name="Version">The server-assigned version number, starting at 1.</param>
    /// <param name="RecordedAtUtc">When the server saved the version.</param>
    /// <param name="FetchedAtUtc">When the submitting client read the page.</param>
    /// <param name="SiteUpdatedAt">The site's update time, Europe/Kyiv wall-clock time, or null when unknown.</param>
    public sealed record VersionSummaryDto(
        int Version,
        DateTimeOffset RecordedAtUtc,
        DateTimeOffset FetchedAtUtc,
        DateTime? SiteUpdatedAt);
}
