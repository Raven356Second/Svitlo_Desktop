using Svitlo_Contracts.Ask;

namespace Svitlo_Api.Dto
{
    /// <summary>A checked query and the schedule data for it, ready for the streamed answer (FR-32, step 2).</summary>
    /// <param name="Query">The checked query.</param>
    /// <param name="Data">The schedule data as plain text lines.</param>
    /// <param name="Today">Today's date in Kyiv.</param>
    public sealed record AskPlan(AskQueryDto Query, string Data, DateOnly Today);
}
