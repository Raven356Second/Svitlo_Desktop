using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Svitlo_Api.Data;

namespace Svitlo_Api.Helpers
{
    /// <summary>Connection string access, the startup log of the database target and Development migration (FR-2).</summary>
    public static class DatabaseSetupHelper
    {
        public const string ConnectionStringName = "Svitlo";

        /// <summary>Returns <c>ConnectionStrings:Svitlo</c>.</summary>
        /// <exception cref="InvalidOperationException">The connection string is not configured.</exception>
        public static string GetConnectionString(IConfiguration configuration)
        {
            string? connectionString = configuration.GetConnectionString(ConnectionStringName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("ConnectionStrings:" + ConnectionStringName + " is not configured.");
            }

            return connectionString;
        }

        /// <summary>Logs the server and database names, never the rest of the connection string.</summary>
        public static void LogTarget(IConfiguration configuration, ILogger logger)
        {
            SqlConnectionStringBuilder builder = new SqlConnectionStringBuilder(GetConnectionString(configuration));
            logger.LogInformation("Database target: server {Server}, database {Database}.", builder.DataSource, builder.InitialCatalog);
        }

        /// <summary>Applies pending migrations. Called in Development only; production uses the idempotent script.</summary>
        public static async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken)
        {
            using (IServiceScope scope = services.CreateScope())
            {
                SvitloDbContext db = scope.ServiceProvider.GetRequiredService<SvitloDbContext>();
                await db.Database.MigrateAsync(cancellationToken);
            }
        }
    }
}
