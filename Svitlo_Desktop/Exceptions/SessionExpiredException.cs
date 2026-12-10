namespace Svitlo_Desktop.Exceptions
{
    /// <summary>
    /// The user is not signed in, or the refresh token was rejected. The saved session is already deleted; the app switches
    /// to limited mode case (c) (FR-23).
    /// </summary>
    public sealed class SessionExpiredException : Exception
    {
        public const string ExpiredMessage = "Session expired – sign in again";

        public SessionExpiredException(string message)
            : base(message)
        {
        }
    }
}
