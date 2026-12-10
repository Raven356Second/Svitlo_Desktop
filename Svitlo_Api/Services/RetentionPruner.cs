using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Svitlo_Api.Data;
using Svitlo_Api.Dto;
using Svitlo_Core.Helpers;

namespace Svitlo_Api.Services
{
    /// <summary>
    /// Deletes versions whose schedule date is older than today in Europe/Kyiv minus <c>Retention:Days</c>, and expired
    /// refresh tokens (FR-19). Accounts and settings are never touched.
    /// </summary>
    public sealed class RetentionPruner
    {
        public const string DaysKey = "Retention:Days";

        public const int DefaultDays = 7;

        private readonly SvitloDbContext _db;
        private readonly IConfiguration _configuration;
        private readonly TimeProvider _time;
        private readonly ILogger<RetentionPruner> _logger;

        public RetentionPruner(SvitloDbContext db, IConfiguration configuration, TimeProvider time, ILogger<RetentionPruner> logger)
        {
            _db = db;
            _configuration = configuration;
            _time = time;
            _logger = logger;
        }

        /// <summary>Runs one prune. Returns null, after logging a warning, when <c>Retention:Days</c> is invalid.</summary>
        public async Task<PruneResult?> PruneAsync(CancellationToken cancellationToken)
        {
            int? days = ReadDays();
            if (days == null)
            {
                return null;
            }

            DateTimeOffset now = _time.GetUtcNow();
            DateOnly cutoff = KyivTimeHelper.Today(now).AddDays(-days.Value);
            DateTime utcNow = now.UtcDateTime;

            int deletedVersions = await _db.ScheduleSnapshots
                .Where(snapshot => snapshot.ScheduleDate < cutoff)
                .ExecuteDeleteAsync(cancellationToken);
            int deletedTokens = await _db.RefreshTokens
                .Where(token => token.ExpiresAtUtc < utcNow)
                .ExecuteDeleteAsync(cancellationToken);

            _logger.LogInformation(
                "Retention: deleted {Versions} versions dated before {Cutoff} and {Tokens} expired refresh tokens.",
                deletedVersions,
                cutoff,
                deletedTokens);
            return new PruneResult(cutoff, deletedVersions, deletedTokens);
        }

        private int? ReadDays()
        {
            string? raw = _configuration[DaysKey];
            if (raw == null)
            {
                return DefaultDays;
            }

            if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out int days) && days >= 1)
            {
                return days;
            }

            _logger.LogWarning("{Key} must be a whole number of at least 1, so nothing was pruned.", DaysKey);
            return null;
        }
    }
}
