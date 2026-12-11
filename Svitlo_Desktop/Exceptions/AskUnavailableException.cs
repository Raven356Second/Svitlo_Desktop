namespace Svitlo_Desktop.Exceptions
{
    /// <summary>The server has no Anthropic key, so Ask cannot be used (FR-31). The rest of the app is not affected.</summary>
    public sealed class AskUnavailableException : Exception
    {
        public AskUnavailableException(string message)
            : base(message)
        {
        }
    }
}
