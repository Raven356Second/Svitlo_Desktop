namespace Svitlo_Api.Dto
{
    /// <summary>What Claude needs to turn a question into a query (FR-32, step 1).</summary>
    /// <param name="Today">Today's date in Kyiv.</param>
    /// <param name="SelectedQueue">The queue selected in the desktop app.</param>
    /// <param name="DatesWithData">The dates of the selected queue that have versions, newest first.</param>
    public sealed record AskContext(DateOnly Today, string SelectedQueue, IReadOnlyList<DateOnly> DatesWithData);
}
