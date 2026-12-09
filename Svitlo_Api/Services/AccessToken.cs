namespace Svitlo_Api.Services
{
    /// <summary>A signed access token and its expiry.</summary>
    public sealed record AccessToken(string Value, DateTimeOffset ExpiresAtUtc);
}
