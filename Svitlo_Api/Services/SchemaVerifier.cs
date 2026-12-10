using Microsoft.EntityFrameworkCore;
using Svitlo_Api.Data;
using Svitlo_Api.Services.Interfaces;

namespace Svitlo_Api.Services
{
    /// <inheritdoc cref="ISchemaVerifier"/>
    public sealed class SchemaVerifier : ISchemaVerifier
    {
        private readonly ILogger<SchemaVerifier> _logger;

        public SchemaVerifier(ILogger<SchemaVerifier> logger)
        {
            _logger = logger;
        }

        public async Task<bool> IsCurrentAsync(SvitloDbContext db, CancellationToken cancellationToken)
        {
            List<string> applied = (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
            List<string> known = db.Database.GetMigrations().ToList();
            List<string> pending = known.Except(applied).ToList();
            List<string> unknown = applied.Except(known).ToList();
            if (pending.Count == 0 && unknown.Count == 0)
            {
                return true;
            }

            _logger.LogCritical(
                "Database schema mismatch. Pending migrations: {Pending}. Unknown applied migrations: {Unknown}.",
                string.Join(", ", pending),
                string.Join(", ", unknown));
            return false;
        }
    }
}
