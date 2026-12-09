namespace Svitlo_Contracts.Health
{
    /// <summary>The API's health (FR-17): "Healthy", or "Unhealthy" with the reason.</summary>
    public sealed record HealthResponse(string Status, string? Reason);
}
