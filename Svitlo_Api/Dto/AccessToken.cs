namespace Svitlo_Api.Dto
{
    /// <summary>A signed access token and its expiry.</summary>
    public sealed record AccessToken(string Value, DateTimeOffset ExpiresAtUtc);
}
