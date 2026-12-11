namespace Svitlo_Api.Exceptions
{
    /// <summary>Claude failed or declined (FR-31). <see cref="Exception.Message"/> is safe to show to the user.</summary>
    public sealed class AskModelException : Exception
    {
        public const string DeclinedMessage = "Claude declined to answer.";

        public const string UnavailableMessage = "Claude is not available right now. Try again later.";

        public AskModelException(string message)
            : base(message)
        {
        }

        public AskModelException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
