using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Svitlo_Api.Helpers;

namespace Svitlo_Api.Data
{
    /// <summary>
    /// Used by <c>dotnet ef</c>. It always targets the Development database (FR-2): production migrations are applied
    /// with the idempotent script, never by the tools.
    /// </summary>
    public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<SvitloDbContext>
    {
        public SvitloDbContext CreateDbContext(string[] args)
        {
            IConfigurationRoot configuration = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: false)
                .AddJsonFile("appsettings.Development.json", optional: false)
                .Build();

            string connectionString = configuration.GetConnectionString(DatabaseSetupHelper.ConnectionStringName)
                ?? throw new InvalidOperationException("appsettings.Development.json has no ConnectionStrings:Svitlo.");

            DbContextOptions<SvitloDbContext> options = new DbContextOptionsBuilder<SvitloDbContext>()
                .UseSqlServer(connectionString)
                .Options;
            return new SvitloDbContext(options);
        }
    }
}
