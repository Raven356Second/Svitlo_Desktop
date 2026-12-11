namespace Svitlo_Api.Dto
{
    /// <summary>The query exactly as Claude returned it (FR-32, step 1). Nothing in it is trusted until it is checked.</summary>
    public sealed record AskQueryDraft(
        string? Queue,
        IReadOnlyList<string>? Dates,
        string? FromTime,
        string? ToTime,
        string? Kind,
        string? Topic,
        string? Language);
}
