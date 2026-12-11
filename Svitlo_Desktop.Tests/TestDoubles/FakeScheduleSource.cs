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

        /// <summary>When set, the fetch reports a challenge and waits for this task; it then reports the challenge cleared, unless <see cref="Failure"/> is set (a check that timed out).</summary>
        public Task? ChallengeGate { get; set; }

        public async Task<string> FetchAsync(IProgress<FetchProgress> progress, CancellationToken cancellationToken)
        {
            Fetches++;
            if (ChallengeGate != null)
            {
                progress.Report(FetchProgress.ChallengeShown);
                await ChallengeGate;
            }

            if (Failure != null)
            {
                throw Failure;
            }

            if (ChallengeGate != null)
            {
                progress.Report(FetchProgress.ChallengeCleared);
            }

            return Json ?? throw new InvalidOperationException("No JSON configured.");
        }
    }
}
