using Svitlo_Api.Data;
using Svitlo_Api.Services.Interfaces;

namespace Svitlo_Api.Tests.TestInfrastructure
{
    /// <summary>Reports the schema as current. The SQLite test database is created from the model, not by migrations.</summary>
    public sealed class AlwaysCurrentSchemaVerifier : ISchemaVerifier
    {
        public Task<bool> IsCurrentAsync(SvitloDbContext db, CancellationToken cancellationToken)
        {
            return Task.FromResult(true);
        }
    }
}
