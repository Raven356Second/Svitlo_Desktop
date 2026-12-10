namespace Svitlo_Api.Dto
{
    /// <summary>What one retention run deleted.</summary>
    public sealed record PruneResult(DateOnly Cutoff, int DeletedVersions, int DeletedRefreshTokens);
}
