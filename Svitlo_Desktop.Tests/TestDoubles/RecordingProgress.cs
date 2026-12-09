namespace Svitlo_Desktop.Tests.TestDoubles
{
    /// <summary>Records progress reports synchronously, unlike <see cref="Progress{T}"/>, which posts them later.</summary>
    internal sealed class RecordingProgress<T> : IProgress<T>
    {
        private readonly List<T> _reports = new List<T>();

        public IReadOnlyList<T> Reports
        {
            get
            {
                lock (_reports)
                {
                    return _reports.ToList();
                }
            }
        }

        public void Report(T value)
        {
            lock (_reports)
            {
                _reports.Add(value);
            }
        }
    }
}
