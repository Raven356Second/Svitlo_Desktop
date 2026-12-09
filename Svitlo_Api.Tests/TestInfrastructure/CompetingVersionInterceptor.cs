using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Svitlo_Api.Data;

namespace Svitlo_Api.Tests.TestInfrastructure
{
    /// <summary>
    /// Simulates a concurrent submission: just before the first save of a version, it inserts another row with the same
    /// queue, date and version number, so the save hits the unique constraint (FR-20). It does this for the first
    /// <c>conflicts</c> saves.
    /// </summary>
    public sealed class CompetingVersionInterceptor : SaveChangesInterceptor
    {
        /// <summary>The hash the competing row gets when it should differ from the submitted content.</summary>
        public const string OtherHash = "0000000000000000000000000000000000000000000000000000000000000000";

        private readonly bool _sameContent;
        private int _remaining;

        public CompetingVersionInterceptor(bool sameContent, int conflicts = 1)
        {
            _sameContent = sameContent;
            _remaining = conflicts;
        }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            DbContext? context = eventData.Context;
            if (_remaining == 0 || context == null)
            {
                return result;
            }

            EntityEntry<ScheduleSnapshot>? pending = context.ChangeTracker.Entries<ScheduleSnapshot>()
                .FirstOrDefault(entry => entry.State == EntityState.Added);
            if (pending == null)
            {
                return result;
            }

            _remaining--;
            ScheduleSnapshot snapshot = pending.Entity;
            string hash = _sameContent ? snapshot.ContentHash : OtherHash;
            DateTime now = DateTime.UtcNow;
            await context.Database.ExecuteSqlAsync(
                $"INSERT INTO ScheduleSnapshots (Queue, ScheduleDate, Version, RecordedAtUtc, FetchedAtUtc, ContentHash) VALUES ({snapshot.Queue}, {snapshot.ScheduleDate}, {snapshot.Version}, {now}, {now}, {hash})",
                cancellationToken);
            return result;
        }
    }
}
