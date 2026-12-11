using Svitlo_Contracts.Schedules;

namespace Svitlo_Api.Dto
{
    /// <summary>The stored versions of one date that an answer is built from, in <c>Version</c> order. Empty when the date has no data.</summary>
    public sealed record AskDayData(DateOnly Date, IReadOnlyList<VersionDto> Versions);
}
