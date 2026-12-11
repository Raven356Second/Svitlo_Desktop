using Svitlo_Contracts.Ask;

namespace Svitlo_Desktop.Dto
{
    /// <summary>How the server understood the question. Comes first.</summary>
    public sealed record AskUnderstood(AskQueryDto Query) : AskStreamEvent;
}
