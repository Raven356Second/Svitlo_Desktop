namespace Svitlo_Desktop.Services
{
    /// <summary>The result of the health check (FR-17). <see cref="Reason"/> explains why the server is unavailable.</summary>
    public sealed record ServerHealth(bool IsAvailable, string? Reason);
}
