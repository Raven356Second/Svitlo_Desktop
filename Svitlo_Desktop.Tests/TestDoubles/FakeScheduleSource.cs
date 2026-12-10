using Svitlo_Desktop.Dto;
using Svitlo_Desktop.Services.Interfaces;

namespace Svitlo_Desktop.Tests.TestDoubles
{
    /// <summary>Returns fixed schedule JSON, or throws a fixed exception, instead of loading the site.</summary>
    internal sealed class FakeScheduleSource : IScheduleSource
    {
        public string? Json { get; set; }

        public Exception? Failure { get; set; }

        public int Fetches { get; private set; }

        public Task<string> FetchAsync(IProgress<FetchProgress> progress, CancellationToken cancellationToken)
        {
            Fetches++;
            if (Failure != null)
            {
                return Task.FromException<string>(Failure);
            }

            return Task.FromResult(Json ?? throw new InvalidOperationException("No JSON configured."));
        }
    }
}
