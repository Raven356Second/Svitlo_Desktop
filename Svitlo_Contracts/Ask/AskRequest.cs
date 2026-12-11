namespace Svitlo_Contracts.Ask
{
    /// <summary>A question for <c>POST /api/v1/ask</c> (FR-31).</summary>
    /// <param name="Question">The question as the user typed it, 1–<see cref="MaxQuestionLength"/> characters.</param>
    /// <param name="Queue">The queue selected in the desktop app; used when the question names no valid queue.</param>
    public sealed record AskRequest(string Question, string Queue)
    {
        /// <summary>The longest accepted question, in characters.</summary>
        public const int MaxQuestionLength = 500;
    }
}
