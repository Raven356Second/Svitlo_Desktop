namespace Svitlo_Contracts.Auth
{
    /// <summary>Exchanges a refresh token for new tokens. The presented token is revoked (rotation).</summary>
    public sealed record RefreshRequest(string RefreshToken);
}
