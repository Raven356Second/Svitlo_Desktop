namespace Svitlo_Contracts.Schedules
{
    /// <summary>The outcome for one queue and date of a submission.</summary>
    /// <param name="Queue">The queue, such as "1.1", or null when the entry could not be tied to a known queue.</param>
    /// <param name="ScheduleDate">The schedule date, or null when the day key could not be read.</param>
    /// <param name="Status">What the API did with the day.</param>
    /// <param name="Version">The saved version for Saved, or the latest version for Unchanged and Stale.</param>
    /// <param name="Message">The reason for ParseError and Failed.</param>
    public sealed record DaySubmissionResult(
        string? Queue,
        DateOnly? ScheduleDate,
        DaySubmissionStatus Status,
        int? Version,
        string? Message);
}
