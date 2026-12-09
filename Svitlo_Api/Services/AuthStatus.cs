namespace Svitlo_Api.Services
{
    /// <summary>The outcome of an account operation.</summary>
    public enum AuthStatus
    {
        Success = 0,

        /// <summary>A login or password rule is broken, or the current password is wrong.</summary>
        InvalidInput = 1,

        LoginTaken = 2,

        /// <summary>Wrong, unknown or locked credentials, or an invalid refresh token. Never says which.</summary>
        InvalidCredentials = 3,
    }
}
