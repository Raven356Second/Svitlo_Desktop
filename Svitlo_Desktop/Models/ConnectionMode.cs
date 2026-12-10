namespace Svitlo_Desktop.Models
{
    /// <summary>The connection state of the app (FR-17).</summary>
    public enum ConnectionMode
    {
        /// <summary>The startup check or a retry is running.</summary>
        Connecting = 0,
        /// <summary>Signed in to a healthy server: data is saved and history is available.</summary>
        Online = 1,
        /// <summary>Limited mode case (a): the server is unreachable, timed out or answered 503.</summary>
        ServerUnavailable = 2,
        /// <summary>Limited mode case (b): <c>Api:BaseUrl</c> is not configured.</summary>
        NotConfigured = 3,
        /// <summary>Limited mode case (c): the user is not signed in.</summary>
        NotSignedIn = 4,
    }
}
