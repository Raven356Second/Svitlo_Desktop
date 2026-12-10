using Svitlo_Desktop.Services.Interfaces;

namespace Svitlo_Desktop.Tests.TestDoubles
{
    internal sealed class InMemoryLocalSettingsStore : ILocalSettingsStore
    {
        public InMemoryLocalSettingsStore(string? queue = null)
        {
            Queue = queue;
        }

        public string? Queue { get; private set; }

        public string? ReadQueue()
        {
            return Queue;
        }

        public void WriteQueue(string queue)
        {
            Queue = queue;
        }
    }
}
