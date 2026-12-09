namespace Svitlo_Contracts.Schedules
{
    /// <summary>
    /// A fetched schedule sent to the API (FR-9). The API parses <paramref name="ScheduleJson"/> itself.
    /// </summary>
    /// <param name="ScheduleJson">The raw <c>DisconSchedule.fact</c> JSON as read from the page.</param>
    /// <param name="FetchedAtUtc">When the client read the page.</param>
    public sealed record SubmitScheduleRequest(string ScheduleJson, DateTimeOffset FetchedAtUtc);
}
