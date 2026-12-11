namespace Svitlo_Contracts.Ask
{
    /// <summary>Why the answer stopped early (the <c>error</c> event). The text is safe to show to the user.</summary>
    public sealed record AskErrorDto(string Message);
}
