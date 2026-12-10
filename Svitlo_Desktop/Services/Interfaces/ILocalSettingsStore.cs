namespace Svitlo_Desktop.Services.Interfaces
{
    /// <summary>The local queue cache (FR-26).</summary>
    public interface ILocalSettingsStore
    {
        /// <summary>Returns the cached queue, or null when none is cached or the cached value is not a known queue.</summary>
        string? ReadQueue();

        /// <summary>Caches the queue. Failures are logged, not thrown.</summary>
        void WriteQueue(string queue);
    }
}
