namespace Svitlo_Contracts.Settings
{
    /// <summary>The account's selected queue (FR-10), or null when none is saved.</summary>
    public sealed record QueueSettingDto(string? Queue);
}
