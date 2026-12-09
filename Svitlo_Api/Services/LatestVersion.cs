namespace Svitlo_Api.Services
{
    /// <summary>The fields of the latest version that the FR-9 save decision needs.</summary>
    public sealed record LatestVersion(int Version, string ContentHash, DateTime? SiteUpdatedAt);
}
