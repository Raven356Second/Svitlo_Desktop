using Microsoft.EntityFrameworkCore;
using Svitlo_Api.Data;
using Svitlo_Contracts.Schedules;

namespace Svitlo_Api.Services
{
    /// <summary>Reads the shared versions for the history and diff views (FR-11, FR-13, FR-14) and for Ask (FR-32).</summary>
    public sealed class ScheduleQueryService
    {
        private readonly SvitloDbContext _db;

        public ScheduleQueryService(SvitloDbContext db)
        {
            _db = db;
        }

        /// <summary>Returns every date with at least one version of the queue, newest first.</summary>
        public async Task<IReadOnlyList<DateOnly>> GetDatesAsync(string queue, CancellationToken cancellationToken)
        {
            return await _db.ScheduleSnapshots.AsNoTracking()
                .Where(snapshot => snapshot.Queue == queue)
                .Select(snapshot => snapshot.ScheduleDate)
                .Distinct()
                .OrderByDescending(date => date)
                .ToListAsync(cancellationToken);
        }

        /// <summary>Returns the versions of the queue and date in <c>Version</c> order.</summary>
        public async Task<IReadOnlyList<VersionSummaryDto>> GetVersionsAsync(string queue, DateOnly date, CancellationToken cancellationToken)
        {
            List<ScheduleSnapshot> snapshots = await _db.ScheduleSnapshots.AsNoTracking()
                .Where(snapshot => snapshot.Queue == queue && snapshot.ScheduleDate == date)
                .OrderBy(snapshot => snapshot.Version)
                .ToListAsync(cancellationToken);
            return snapshots
                .Select(snapshot => new VersionSummaryDto(
                    snapshot.Version,
                    new DateTimeOffset(snapshot.RecordedAtUtc),
                    new DateTimeOffset(snapshot.FetchedAtUtc),
                    snapshot.SiteUpdatedAt))
                .ToList();
        }

        /// <summary>Returns one version with its intervals in start order, or null when it does not exist.</summary>
        public async Task<VersionDto?> GetVersionAsync(string queue, DateOnly date, int version, CancellationToken cancellationToken)
        {
            ScheduleSnapshot? snapshot = await _db.ScheduleSnapshots.AsNoTracking()
                .Include(candidate => candidate.Intervals)
                .FirstOrDefaultAsync(
                    candidate => candidate.Queue == queue && candidate.ScheduleDate == date && candidate.Version == version,
                    cancellationToken);
            if (snapshot == null)
            {
                return null;
            }

            return ToDto(snapshot);
        }

        /// <summary>Returns the newest <paramref name="count"/> versions of the queue and date with their intervals, in <c>Version</c> order.</summary>
        public async Task<IReadOnlyList<VersionDto>> GetLatestVersionsAsync(string queue, DateOnly date, int count, CancellationToken cancellationToken)
        {
            List<ScheduleSnapshot> snapshots = await _db.ScheduleSnapshots.AsNoTracking()
                .Include(snapshot => snapshot.Intervals)
                .Where(snapshot => snapshot.Queue == queue && snapshot.ScheduleDate == date)
                .OrderByDescending(snapshot => snapshot.Version)
                .Take(count)
                .ToListAsync(cancellationToken);
            return snapshots
                .OrderBy(snapshot => snapshot.Version)
                .Select(ToDto)
                .ToList();
        }

        private static VersionDto ToDto(ScheduleSnapshot snapshot)
        {
            List<IntervalDto> intervals = snapshot.Intervals
                .OrderBy(interval => interval.StartCell)
                .Select(interval => new IntervalDto(interval.StartCell, interval.EndCell, (IntervalKind)interval.Kind))
                .ToList();
            return new VersionDto(
                snapshot.Queue,
                snapshot.ScheduleDate,
                snapshot.Version,
                new DateTimeOffset(snapshot.RecordedAtUtc),
                new DateTimeOffset(snapshot.FetchedAtUtc),
                snapshot.SiteUpdatedAt,
                intervals);
        }
    }
}
