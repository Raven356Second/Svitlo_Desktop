using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Svitlo_Api.Data;
using Svitlo_Api.Dto;
using Svitlo_Api.Services;
using Svitlo_Api.Tests.TestInfrastructure;

namespace Svitlo_Api.Tests.Services
{
    public class RetentionPrunerTests
    {
        /// <summary>12:00 in Kyiv on 2026-12-03.</summary>
        private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

        private static async Task<PruneResult?> PruneAsync(SqliteTestDatabase database, string? days, ListLogger<RetentionPruner>? logger = null)
        {
            Dictionary<string, string?> values = new Dictionary<string, string?>();
            if (days != null)
            {
                values[RetentionPruner.DaysKey] = days;
            }

            IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
            using (SvitloDbContext db = database.CreateContext())
            {
                RetentionPruner pruner = new RetentionPruner(db, configuration, new FakeTimeProvider(Now), logger ?? new ListLogger<RetentionPruner>());
                return await pruner.PruneAsync(CancellationToken.None);
            }
        }

        private static async Task SeedVersionsAsync(SqliteTestDatabase database)
        {
            using (SvitloDbContext db = database.CreateContext())
            {
                db.ScheduleSnapshots.Add(Snapshot(new DateOnly(2026, 11, 25), 2));
                db.ScheduleSnapshots.Add(Snapshot(new DateOnly(2026, 11, 26), 1));
                await db.SaveChangesAsync();
            }
        }

        private static ScheduleSnapshot Snapshot(DateOnly date, int intervals)
        {
            ScheduleSnapshot snapshot = new ScheduleSnapshot
            {
                Queue = "1.1",
                ScheduleDate = date,
                Version = 1,
                FetchedAtUtc = Now.UtcDateTime,
                ContentHash = new string('a', 64),
            };
            for (int index = 0; index < intervals; index++)
            {
                snapshot.Intervals.Add(new SnapshotInterval { StartCell = (byte)(index * 4), EndCell = (byte)((index * 4) + 2), Kind = 1 });
            }

            return snapshot;
        }

        private static async Task<List<DateOnly>> RemainingDatesAsync(SqliteTestDatabase database)
        {
            using (SvitloDbContext db = database.CreateContext())
            {
                return await db.ScheduleSnapshots.Select(snapshot => snapshot.ScheduleDate).OrderBy(date => date).ToListAsync();
            }
        }

        [Fact(DisplayName = "Deletes versions dated before today in Kyiv minus N days, with their intervals, and keeps later dates")]
        public async Task Prune_SevenDays_DeletesOlderDatesAndIntervals()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                await SeedVersionsAsync(database);

                PruneResult? result = await PruneAsync(database, "7");

                Assert.Equal(new DateOnly(2026, 11, 26), result!.Cutoff);
                Assert.Equal(1, result.DeletedVersions);
                Assert.Equal(new[] { new DateOnly(2026, 11, 26) }, await RemainingDatesAsync(database));
                using (SvitloDbContext db = database.CreateContext())
                {
                    Assert.Equal(1, await db.ShutdownIntervals.CountAsync());
                }
            }
        }

        [Fact(DisplayName = "Uses 7 days when Retention:Days is missing")]
        public async Task Prune_KeyMissing_UsesSevenDays()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                await SeedVersionsAsync(database);

                PruneResult? result = await PruneAsync(database, null);

                Assert.Equal(new DateOnly(2026, 11, 26), result!.Cutoff);
                Assert.Equal(new[] { new DateOnly(2026, 11, 26) }, await RemainingDatesAsync(database));
            }
        }

        [Theory(DisplayName = "Deletes nothing and logs one warning when Retention:Days is not a whole number of at least 1")]
        [InlineData("0")]
        [InlineData("-3")]
        [InlineData("abc")]
        [InlineData("")]
        public async Task Prune_InvalidDays_DeletesNothing(string days)
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                await SeedVersionsAsync(database);
                ListLogger<RetentionPruner> logger = new ListLogger<RetentionPruner>();

                PruneResult? result = await PruneAsync(database, days, logger);

                Assert.Null(result);
                Assert.Equal(2, (await RemainingDatesAsync(database)).Count);
                Assert.Single(logger.Entries, entry => entry.Level == LogLevel.Warning);
            }
        }

        [Fact(DisplayName = "Removes expired refresh tokens but keeps valid tokens and accounts")]
        public async Task Prune_ExpiredTokens_AreRemoved()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                Guid accountId = await database.AddAccountAsync();
                using (SvitloDbContext db = database.CreateContext())
                {
                    db.RefreshTokens.Add(Token(accountId, 'e', Now.UtcDateTime.AddDays(-1)));
                    db.RefreshTokens.Add(Token(accountId, 'v', Now.UtcDateTime.AddDays(10)));
                    await db.SaveChangesAsync();
                }

                PruneResult? result = await PruneAsync(database, "7");

                Assert.Equal(1, result!.DeletedRefreshTokens);
                using (SvitloDbContext db = database.CreateContext())
                {
                    Assert.Equal(new string('v', 64), await db.RefreshTokens.Select(token => token.TokenHash).SingleAsync());
                    Assert.Equal(1, await db.Accounts.CountAsync());
                }
            }
        }

        private static RefreshToken Token(Guid accountId, char hashCharacter, DateTime expiresAtUtc)
        {
            return new RefreshToken
            {
                UserId = accountId,
                SessionId = Guid.NewGuid(),
                TokenHash = new string(hashCharacter, 64),
                CreatedAtUtc = expiresAtUtc.AddDays(-30),
                ExpiresAtUtc = expiresAtUtc,
            };
        }
    }
}
