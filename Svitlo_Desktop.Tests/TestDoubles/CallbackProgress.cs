using Svitlo_Desktop.Services;

namespace Svitlo_Desktop.Tests.TestDoubles
{
    /// <summary>Calls back synchronously for every fetch progress report.</summary>
    internal sealed class CallbackProgress : IProgress<FetchProgress>
    {
        private readonly Action<FetchProgress> _callback;

        public CallbackProgress(Action<FetchProgress> callback)
        {
            _callback = callback;
        }

        public void Report(FetchProgress value)
        {
            _callback(value);
        }
    }
}
