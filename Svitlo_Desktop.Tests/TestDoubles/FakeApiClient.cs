using System.Runtime.CompilerServices;
using Svitlo_Contracts.Schedules;
using Svitlo_Desktop.Dto;
using Svitlo_Desktop.Services.Interfaces;

namespace Svitlo_Desktop.Tests.TestDoubles
{
    /// <summary>
    /// An in-memory API for view-model tests: stored versions per queue and date, a configurable health result, session
    /// and submission outcome.
    /// </summary>
    internal sealed class FakeApiClient : ISvitloApiClient
    {
        private readonly Dictionary<(string Queue, DateOnly Date), List<VersionDto>> _versions = new Dictionary<(string, DateOnly), List<VersionDto>>();

        public bool IsConfigured { get; set; } = true;

        public bool IsSignedIn { get; private set; }

        public ServerHealth Health { get; set; } = new ServerHealth(true, null);

        public ResumeResult Resume { get; set; } = ResumeResult.Resumed;

        public string? ServerQueue { get; set; }

        public SubmitScheduleResponse? SubmitResponse { get; set; }

        public Exception? SubmitFailure { get; set; }

        public int Submissions { get; private set; }

        public int SignOuts { get; private set; }

        /// <summary>Holds back the version list for a date until the task completes, to test overlapping loads.</summary>
        public Dictionary<DateOnly, Task> VersionsGates { get; } = new Dictionary<DateOnly, Task>();

        /// <summary>Holds back every queue save until the task completes.</summary>
        public Task QueueSaveGate { get; set; } = Task.CompletedTask;

        /// <summary>The queues sent to the server, in the order the requests started.</summary>
        public List<string> QueueSaves { get; } = new List<string>();

        /// <summary>The failure for sign-in, registration and password change.</summary>
        public Exception? AccountFailure { get; set; }

        public int AccountCalls { get; private set; }

        public string? LastLogin { get; private set; }

        public void AddVersion(string queue, DateOnly date, int version, params IntervalDto[] intervals)
        {
            if (!_versions.TryGetValue((queue, date), out List<VersionDto>? list))
            {
                list = new List<VersionDto>();
                _versions[(queue, date)] = list;
            }

            DateTimeOffset fetched = new DateTimeOffset(2026, 12, 3, 8, 0, 0, TimeSpan.Zero).AddMinutes(version * 10);
            list.Add(new VersionDto(queue, date, version, fetched, fetched, new DateTime(2026, 12, 3, 9, 0, 0), intervals));
        }

        public Task<ServerHealth> CheckHealthAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(Health);
        }

        public Task<ResumeResult> ResumeSessionAsync(CancellationToken cancellationToken)
        {
            IsSignedIn = Resume == ResumeResult.Resumed;
            return Task.FromResult(Resume);
        }

        public Task SignInAsync(string login, string password, CancellationToken cancellationToken)
        {
            LastLogin = login;
            return AccountCall(true);
        }

        public Task RegisterAsync(string login, string password, CancellationToken cancellationToken)
        {
            LastLogin = login;
            return AccountCall(true);
        }

        public Task SignOutAsync(CancellationToken cancellationToken)
        {
            IsSignedIn = false;
            SignOuts++;
            return Task.CompletedTask;
        }

        public Task ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken cancellationToken)
        {
            return AccountCall(IsSignedIn);
        }

        /// <summary>Counts a sign-in, registration or password change and fails it with <see cref="AccountFailure"/> when set.</summary>
        private Task AccountCall(bool signedInAfterSuccess)
        {
            AccountCalls++;
            if (AccountFailure != null)
            {
                return Task.FromException(AccountFailure);
            }

            IsSignedIn = signedInAfterSuccess;
            return Task.CompletedTask;
        }

        public Task<SubmitScheduleResponse> SubmitScheduleAsync(string scheduleJson, DateTimeOffset fetchedAtUtc, CancellationToken cancellationToken)
        {
            Submissions++;
            if (SubmitFailure != null)
            {
                return Task.FromException<SubmitScheduleResponse>(SubmitFailure);
            }

            return Task.FromResult(SubmitResponse ?? new SubmitScheduleResponse(Array.Empty<DaySubmissionResult>()));
        }

        public Task<IReadOnlyList<DateOnly>> GetDatesAsync(string queue, CancellationToken cancellationToken)
        {
            IReadOnlyList<DateOnly> dates = _versions.Keys.Where(key => key.Queue == queue).Select(key => key.Date).ToList();
            return Task.FromResult(dates);
        }

        public async Task<IReadOnlyList<VersionSummaryDto>> GetVersionsAsync(string queue, DateOnly date, CancellationToken cancellationToken)
        {
            if (VersionsGates.TryGetValue(date, out Task? gate))
            {
                await gate;
            }

            return Find(queue, date)
                .Select(version => new VersionSummaryDto(version.Version, version.RecordedAtUtc, version.FetchedAtUtc, version.SiteUpdatedAt))
                .ToList();
        }

        public Task<VersionDto> GetVersionAsync(string queue, DateOnly date, int version, CancellationToken cancellationToken)
        {
            return Task.FromResult(Find(queue, date).Single(candidate => candidate.Version == version));
        }

        public Task<string?> GetSelectedQueueAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(ServerQueue);
        }

        public async Task SetSelectedQueueAsync(string queue, CancellationToken cancellationToken)
        {
            QueueSaves.Add(queue);
            await QueueSaveGate;
            ServerQueue = queue;
        }

        /// <summary>The events every Ask answer streams, in order.</summary>
        public List<AskStreamEvent> AskEvents { get; } = new List<AskStreamEvent>();

        /// <summary>When set, Ask throws it before streaming.</summary>
        public Exception? AskFailure { get; set; }

        /// <summary>Holds back every Ask event after the first until the task completes.</summary>
        public Task AskGate { get; set; } = Task.CompletedTask;

        /// <summary>The questions and queues sent to Ask, in order.</summary>
        public List<(string Question, string Queue)> Asks { get; } = new List<(string Question, string Queue)>();

        public async IAsyncEnumerable<AskStreamEvent> AskAsync(
            string question,
            string queue,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            Asks.Add((question, queue));
            if (AskFailure != null)
            {
                throw AskFailure;
            }

            for (int index = 0; index < AskEvents.Count; index++)
            {
                if (index == 1)
                {
                    await AskGate.WaitAsync(cancellationToken);
                }

                yield return AskEvents[index];
            }
        }

        private IEnumerable<VersionDto> Find(string queue, DateOnly date)
        {
            return _versions.TryGetValue((queue, date), out List<VersionDto>? list) ? list : Enumerable.Empty<VersionDto>();
        }
    }
}
