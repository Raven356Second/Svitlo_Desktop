using Microsoft.EntityFrameworkCore;
using Svitlo_Api.Data;
using Svitlo_Api.Services.Interfaces;

namespace Svitlo_Api.Services
{
    /// <summary>
    /// Tracks whether the database can serve requests (FR-2, FR-17). The schema is checked on first use and the check is
    /// repeated until it completes once, so an unreachable database at startup is not mistaken for a mismatch.
    /// </summary>
    public sealed class DatabaseStatus
    {
        public const string SchemaMismatch = "Database schema mismatch";

        public const string Unavailable = "Database unavailable";

        private const int NotChecked = 0;

        private const int Current = 1;

        private const int Mismatched = 2;

        private readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);
        private readonly IServiceScopeFactory _scopes;
        private readonly ISchemaVerifier _verifier;
        private readonly ILogger<DatabaseStatus> _logger;

        private int _schemaState = NotChecked;

        public DatabaseStatus(IServiceScopeFactory scopes, ISchemaVerifier verifier, ILogger<DatabaseStatus> logger)
        {
            _scopes = scopes;
            _verifier = verifier;
            _logger = logger;
        }

        /// <summary>Returns the reason data endpoints must answer 503, or null when they may run.</summary>
        public async Task<string?> GetBlockingProblemAsync(CancellationToken cancellationToken)
        {
            if (Volatile.Read(ref _schemaState) == NotChecked)
            {
                await CheckSchemaAsync(cancellationToken);
            }

            switch (Volatile.Read(ref _schemaState))
            {
                case Current:
                    return null;
                case Mismatched:
                    return SchemaMismatch;
                default:
                    return Unavailable;
            }
        }

        /// <summary>Returns the reason <c>/health</c> must answer 503, or null when the database is reachable and current.</summary>
        public async Task<string?> GetHealthProblemAsync(CancellationToken cancellationToken)
        {
            string? problem = await GetBlockingProblemAsync(cancellationToken);
            if (problem != null)
            {
                return problem;
            }

            try
            {
                using (IServiceScope scope = _scopes.CreateScope())
                {
                    SvitloDbContext db = scope.ServiceProvider.GetRequiredService<SvitloDbContext>();
                    return await db.Database.CanConnectAsync(cancellationToken) ? null : Unavailable;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogWarning(exception, "The database is not reachable.");
                return Unavailable;
            }
        }

        private async Task CheckSchemaAsync(CancellationToken cancellationToken)
        {
            await _lock.WaitAsync(cancellationToken);
            try
            {
                if (Volatile.Read(ref _schemaState) != NotChecked)
                {
                    return;
                }

                bool current;
                using (IServiceScope scope = _scopes.CreateScope())
                {
                    SvitloDbContext db = scope.ServiceProvider.GetRequiredService<SvitloDbContext>();
                    current = await _verifier.IsCurrentAsync(db, cancellationToken);
                }

                Volatile.Write(ref _schemaState, current ? Current : Mismatched);
                if (current)
                {
                    _logger.LogInformation("The database schema is current.");
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogWarning(exception, "The database schema could not be checked; the check is repeated on the next request.");
            }
            finally
            {
                _lock.Release();
            }
        }
    }
}
