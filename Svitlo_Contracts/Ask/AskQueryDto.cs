namespace Svitlo_Contracts.Ask
{
    /// <summary>How the API understood a question, after its checks (FR-32). Sent as the first <c>query</c> event.</summary>
    /// <param name="Queue">The queue the answer is about.</param>
    /// <param name="Dates">The schedule dates the answer is about, 1–7, in ascending order.</param>
    /// <param name="FromCell">The start of the time window as a cell boundary, 0–47.</param>
    /// <param name="ToCell">The end of the time window as a cell boundary, 1–48 (48 is 24:00).</param>
    /// <param name="Kind">Which outage kinds the question asks about.</param>
    /// <param name="Topic">What the question asks about.</param>
    /// <param name="Language">The answer language: <c>uk</c> or <c>en</c>.</param>
    public sealed record AskQueryDto(
        string Queue,
        IReadOnlyList<DateOnly> Dates,
        int FromCell,
        int ToCell,
        AskOutageKind Kind,
        AskTopic Topic,
        string Language);
}
