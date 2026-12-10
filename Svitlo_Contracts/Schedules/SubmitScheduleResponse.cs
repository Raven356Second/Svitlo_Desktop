namespace Svitlo_Contracts.Schedules
{
    /// <summary>One result per queue and date in the submitted data, plus one per entry that could not be parsed.</summary>
    public sealed record SubmitScheduleResponse(IReadOnlyList<DaySubmissionResult> Results);
}
