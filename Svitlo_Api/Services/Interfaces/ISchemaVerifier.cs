using Svitlo_Api.Data;

namespace Svitlo_Api.Services.Interfaces
{
    /// <summary>Compares the database's applied migrations with the migrations the API was built with (FR-2).</summary>
    public interface ISchemaVerifier
    {
        /// <summary>Returns true when no migration is pending and none is unknown.</summary>
        Task<bool> IsCurrentAsync(SvitloDbContext db, CancellationToken cancellationToken);
    }
}
