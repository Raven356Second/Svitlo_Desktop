namespace Svitlo_Desktop.Dto
{
    /// <summary>The answer stopped early; <see cref="Message"/> is safe to show. Nothing follows it.</summary>
    public sealed record AskFailed(string Message) : AskStreamEvent;
}
