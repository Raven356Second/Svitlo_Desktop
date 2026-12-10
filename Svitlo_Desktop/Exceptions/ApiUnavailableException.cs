namespace Svitlo_Desktop.Exceptions
{
    /// <summary>
    /// The API could not be used: no connection, a timeout, an untrusted certificate or a 503 answer. The app switches to
    /// limited mode case (a) (FR-17).
    /// </summary>
    public sealed class ApiUnavailableException : Exception
    {
        public ApiUnavailableException(string message)
            : base(message)
        {
        }

        public ApiUnavailableException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
