namespace Svitlo_Desktop.Services
{
    /// <summary>The outcome of a silent sign-in with the saved refresh token (FR-23).</summary>
    public enum ResumeResult
    {
        /// <summary>No session is saved.</summary>
        NoSession = 0,
        /// <summary>The saved session was renewed; the user is signed in.</summary>
        Resumed = 1,
        /// <summary>The server rejected the saved session, which was deleted.</summary>
        Expired = 2,
    }
}
