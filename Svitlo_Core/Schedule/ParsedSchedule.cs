namespace Svitlo_Core.Schedule
{
    /// <summary>
    /// The result of parsing the site's schedule data.
    /// </summary>
    /// <param name="Days">Every queue and date that parsed successfully.</param>
    /// <param name="Errors">Every queue or date that failed; the others are unaffected.</param>
    /// <param name="SiteUpdatedAt">The site's "update" value as Europe/Kyiv wall-clock time, or null when missing or unreadable.</param>
    /// <param name="Today">The site's "today" value as a Europe/Kyiv date, or null when missing.</param>
    public sealed record ParsedSchedule(
        IReadOnlyList<DaySchedule> Days,
        IReadOnlyList<DayParseError> Errors,
        DateTime? SiteUpdatedAt,
        DateOnly? Today);
}
