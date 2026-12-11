namespace Svitlo_Desktop.Dto
{
    /// <summary>A piece of the answer, to append to the text so far.</summary>
    public sealed record AskText(string Text) : AskStreamEvent;
}
