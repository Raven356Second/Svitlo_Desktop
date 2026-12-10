namespace Svitlo_Contracts.Auth
{
    /// <summary>Ends the session of the presented refresh token on the server (FR-24).</summary>
    public sealed record SignOutRequest(string RefreshToken);
}
