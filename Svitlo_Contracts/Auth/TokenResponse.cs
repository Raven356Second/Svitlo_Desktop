namespace Svitlo_Contracts.Auth
{
    /// <summary>
    /// The tokens returned by registration, sign-in and refresh. The client keeps the access token in memory only and
    /// stores only the refresh token, encrypted.
    /// </summary>
    public sealed record TokenResponse(
        string AccessToken,
        DateTimeOffset AccessTokenExpiresAtUtc,
        string RefreshToken,
        DateTimeOffset RefreshTokenExpiresAtUtc);
}
