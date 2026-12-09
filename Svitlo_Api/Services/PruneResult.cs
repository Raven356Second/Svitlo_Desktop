namespace Svitlo_Api.Services
{
    /// <summary>What one retention run deleted.</summary>
    public sealed record PruneResult(DateOnly Cutoff, int DeletedVersions, int DeletedRefreshTokens);
}
