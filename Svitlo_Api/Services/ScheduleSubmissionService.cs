using Microsoft.EntityFrameworkCore;
using Svitlo_Api.Data;
using Svitlo_Api.Dto;
using Svitlo_Api.Helpers;
using Svitlo_Contracts.Schedules;
using Svitlo_Core.Helpers;
using Svitlo_Core.Schedule;

namespace Svitlo_Api.Services
{
    /// <summary>
    /// Parses a submitted schedule and saves a new version for each queue and date whose content changed
    /// (FR-9, FR-20). Versions are shared by all accounts.
    /// </summary>
    public sealed class ScheduleSubmissionService
    {
        public const int MaxAttempts = 3;

        /// <summary>How far the site's update time may be ahead of the server's Kyiv time before it is ignored (FR-29).</summary>
        public static readonly TimeSpan MaxClockAhead = TimeSpan.FromMinutes(5);

        private readonly SvitloDbContext _db;
        private readonly TimeProvider _time;
        private readonly ILogger<ScheduleSubmissionService> _logger;

        public ScheduleSubmissionService(SvitloDbContext db, TimeProvider time, ILogger<ScheduleSubmissionService> logger)
        {
            _db = db;
            _time = time;
            _logger = logger;
        }

        /// <summary>Processes every day in the data independently and returns one result per day.</summary>
        /// <exception cref="Svitlo_Core.Exceptions.ScheduleFormatException">The text is not JSON or has no "data" object.</exception>
        public async Task<SubmitScheduleResponse> SubmitAsync(
            string scheduleJson,
            DateTimeOffset fetchedAtUtc,
            Guid accountId,
            CancellationToken cancellationToken)
        {
            ParsedSchedule parsed = ScheduleParser.Parse(scheduleJson);
            List<DaySubmissionResult> results = new List<DaySubmissionResult>();
            foreach (DayParseError error in parsed.Errors)
            {
                string? queue = QueuesHelper.IsValid(error.QueueKey) ? error.QueueKey : null;
                results.Add(new DaySubmissionResult(queue, error.Date, DaySubmissionStatus.ParseError, null, SafeTextHelper.Limit(error.Message)));
            }

            DateTime? siteUpdatedAt = TrustedSiteUpdate(parsed.SiteUpdatedAt, accountId);
            IEnumerable<DaySchedule> days = parsed.Days.OrderBy(day => day.Date).ThenBy(day => day.Queue, StringComparer.Ordinal);
            foreach (DaySchedule day in days)
            {
                results.Add(await SaveDayAsync(day, siteUpdatedAt, fetchedAtUtc.UtcDateTime, accountId, cancellationToken));
            }

            _logger.LogInformation(
                "Submission by account {AccountId}: {Saved} saved, {Unchanged} unchanged, {Stale} stale, {ParseErrors} parse errors, {Failed} failed.",
                accountId,
                Count(results, DaySubmissionStatus.Saved),
                Count(results, DaySubmissionStatus.Unchanged),
                Count(results, DaySubmissionStatus.Stale),
                Count(results, DaySubmissionStatus.ParseError),
                Count(results, DaySubmissionStatus.Failed));
            return new SubmitScheduleResponse(results);
        }

        /// <summary>
        /// Saves the day as latest + 1 unless it is stale or unchanged. When a concurrent submission took the same version
        /// number, the decision is made again against the new latest version, at most <see cref="MaxAttempts"/> times.
        /// </summary>
        private async Task<DaySubmissionResult> SaveDayAsync(
            DaySchedule day,
            DateTime? siteUpdatedAt,
            DateTime fetchedAtUtc,
            Guid accountId,
            CancellationToken cancellationToken)
        {
            IReadOnlyList<ShutdownInterval> intervals = day.GetIntervals();
            string contentHash = ContentHasher.Compute(intervals);

            for (int attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                LatestVersion? latest = await FindLatestAsync(day, cancellationToken);
                if (latest != null)
                {
                    if (siteUpdatedAt != null && latest.SiteUpdatedAt != null && siteUpdatedAt < latest.SiteUpdatedAt)
                    {
                        return Result(day, DaySubmissionStatus.Stale, latest.Version, null);
                    }

                    if (latest.ContentHash == contentHash)
                    {
                        return Result(day, DaySubmissionStatus.Unchanged, latest.Version, null);
                    }
                }

                int version = (latest?.Version ?? 0) + 1;
                ScheduleSnapshot snapshot = new ScheduleSnapshot
                {
                    Queue = day.Queue,
                    ScheduleDate = day.Date,
                    Version = version,
                    FetchedAtUtc = fetchedAtUtc,
                    SiteUpdatedAt = siteUpdatedAt,
                    ContentHash = contentHash,
                    CreatedByUserId = accountId,
                    Intervals = intervals.Select(ToEntity).ToList(),
                };
                _db.ScheduleSnapshots.Add(snapshot);

                try
                {
                    await _db.SaveChangesAsync(cancellationToken);
                    return Result(day, DaySubmissionStatus.Saved, version, null);
                }
                catch (DbUpdateException)
                {
                    _db.ChangeTracker.Clear();
                    LatestVersion? now = await FindLatestAsync(day, cancellationToken);
                    if (now == null || now.Version < version)
                    {
                        throw;
                    }

                    _logger.LogInformation(
                        "Version {Version} of queue {Queue} on {Date} was taken by a concurrent submission (attempt {Attempt}).",
                        version,
                        day.Queue,
                        day.Date,
                        attempt);
                }
            }

            _logger.LogWarning("Gave up saving queue {Queue} on {Date} after {Attempts} conflicting attempts.", day.Queue, day.Date, MaxAttempts);
            return Result(day, DaySubmissionStatus.Failed, null, "The day kept conflicting with concurrent submissions. Try again.");
        }

        /// <summary>
        /// Returns the site's update time, or null when it is more than <see cref="MaxClockAhead"/> ahead of the server's
        /// Kyiv time. A forged future time would otherwise make every later real submission of the day stale.
        /// </summary>
        private DateTime? TrustedSiteUpdate(DateTime? siteUpdatedAt, Guid accountId)
        {
            if (siteUpdatedAt == null)
            {
                return null;
            }

            DateTime kyivNow = KyivTimeHelper.WallClock(_time.GetUtcNow());
            if (siteUpdatedAt.Value > kyivNow.Add(MaxClockAhead))
            {
                _logger.LogWarning("Ignored a site update time in the future, submitted by account {AccountId}.", accountId);
                return null;
            }

            return siteUpdatedAt;
        }

        private async Task<LatestVersion?> FindLatestAsync(DaySchedule day, CancellationToken cancellationToken)
        {
            return await _db.ScheduleSnapshots.AsNoTracking()
                .Where(snapshot => snapshot.Queue == day.Queue && snapshot.ScheduleDate == day.Date)
                .OrderByDescending(snapshot => snapshot.Version)
                .Select(snapshot => new LatestVersion(snapshot.Version, snapshot.ContentHash, snapshot.SiteUpdatedAt))
                .FirstOrDefaultAsync(cancellationToken);
        }

        private static SnapshotInterval ToEntity(ShutdownInterval interval)
        {
            return new SnapshotInterval
            {
                StartCell = (byte)interval.StartCell,
                EndCell = (byte)interval.EndCell,
                Kind = (byte)interval.Kind,
            };
        }

        private static DaySubmissionResult Result(DaySchedule day, DaySubmissionStatus status, int? version, string? message)
        {
            return new DaySubmissionResult(day.Queue, day.Date, status, version, message);
        }

        private static int Count(List<DaySubmissionResult> results, DaySubmissionStatus status)
        {
            return results.Count(result => result.Status == status);
        }
    }
}
