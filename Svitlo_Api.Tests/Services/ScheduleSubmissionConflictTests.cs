using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Svitlo_Api.Data;
using Svitlo_Api.Services;
using Svitlo_Api.Tests.TestInfrastructure;
using Svitlo_Contracts.Schedules;

namespace Svitlo_Api.Tests.Services
{
    /// <summary>The FR-20 retry after a version-number conflict, made deterministic with an interceptor.</summary>
    public class ScheduleSubmissionConflictTests
    {
        [Fact(DisplayName = "Reports Unchanged when a concurrent submission saved the same content first")]
        public async Task Submit_ConcurrentSameContent_IsUnchanged()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                Guid accountId = await database.AddAccountAsync();
                SubmitScheduleResponse response;
                using (SvitloDbContext db = database.CreateContext(new CompetingVersionInterceptor(sameContent: true)))
                {
                    ScheduleSubmissionService service = new ScheduleSubmissionService(db, TimeProvider.System, NullLogger<ScheduleSubmissionService>.Instance);
                    response = await service.SubmitAsync(FixtureJson.Load(), DateTimeOffset.UtcNow, accountId, CancellationToken.None);
                }

                DaySubmissionResult first = response.Results.Single(result => result.Queue == "1.1");
                Assert.Equal(DaySubmissionStatus.Unchanged, first.Status);
                Assert.Equal(1, first.Version);
                using (SvitloDbContext db = database.CreateContext())
                {
                    Assert.Equal(1, await db.ScheduleSnapshots.CountAsync(snapshot => snapshot.Queue == "1.1"));
                }
            }
        }

        [Fact(DisplayName = "Reports Failed for a day, and saves nothing for it, when three attempts in a row hit a conflict")]
        public async Task Submit_ThreeConflicts_ReportsFailed()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                Guid accountId = await database.AddAccountAsync();
                SubmitScheduleResponse response;
                using (SvitloDbContext db = database.CreateContext(new CompetingVersionInterceptor(sameContent: false, conflicts: ScheduleSubmissionService.MaxAttempts)))
                {
                    ScheduleSubmissionService service = new ScheduleSubmissionService(db, TimeProvider.System, NullLogger<ScheduleSubmissionService>.Instance);
                    response = await service.SubmitAsync(FixtureJson.Load(), DateTimeOffset.UtcNow, accountId, CancellationToken.None);
                }

                DaySubmissionResult first = response.Results.Single(result => result.Queue == "1.1");
                Assert.Equal(DaySubmissionStatus.Failed, first.Status);
                Assert.Null(first.Version);
                using (SvitloDbContext db = database.CreateContext())
                {
                    Assert.True(await db.ScheduleSnapshots
                        .Where(snapshot => snapshot.Queue == "1.1")
                        .AllAsync(snapshot => snapshot.ContentHash == CompetingVersionInterceptor.OtherHash));
                }
            }
        }

        [Fact(DisplayName = "Saves as the next version when a concurrent submission saved different content first")]
        public async Task Submit_ConcurrentDifferentContent_SavesNextVersion()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                Guid accountId = await database.AddAccountAsync();
                SubmitScheduleResponse response;
                using (SvitloDbContext db = database.CreateContext(new CompetingVersionInterceptor(sameContent: false)))
                {
                    ScheduleSubmissionService service = new ScheduleSubmissionService(db, TimeProvider.System, NullLogger<ScheduleSubmissionService>.Instance);
                    response = await service.SubmitAsync(FixtureJson.Load(), DateTimeOffset.UtcNow, accountId, CancellationToken.None);
                }

                DaySubmissionResult first = response.Results.Single(result => result.Queue == "1.1");
                Assert.Equal(DaySubmissionStatus.Saved, first.Status);
                Assert.Equal(2, first.Version);
                using (SvitloDbContext db = database.CreateContext())
                {
                    List<string> hashes = await db.ScheduleSnapshots
                        .Where(snapshot => snapshot.Queue == "1.1")
                        .OrderBy(snapshot => snapshot.Version)
                        .Select(snapshot => snapshot.ContentHash)
                        .ToListAsync();
                    Assert.Equal(2, hashes.Count);
                    Assert.Equal(CompetingVersionInterceptor.OtherHash, hashes[0]);
                    Assert.NotEqual(hashes[0], hashes[1]);
                }
            }
        }
    }
}
