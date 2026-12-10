using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Svitlo_Api.Data;

namespace Svitlo_Api.Tests.TestInfrastructure
{
    /// <summary>An in-memory SQLite database for tests that use the API's services directly.</summary>
    public sealed class SqliteTestDatabase : IDisposable
    {
        private readonly SqliteConnection _connection = new SqliteConnection("DataSource=:memory:");

        public SqliteTestDatabase()
        {
            _connection.Open();
            using (SvitloDbContext db = CreateContext())
            {
                db.Database.EnsureCreated();
            }
        }

        /// <summary>Returns a new context on the shared connection, with optional interceptors. The caller disposes it.</summary>
        public SvitloDbContext CreateContext(params IInterceptor[] interceptors)
        {
            DbContextOptions<SvitloDbContext> options = new DbContextOptionsBuilder<SvitloDbContext>()
                .UseSqlite(_connection)
                .AddInterceptors(interceptors)
                .Options;
            return new SvitloDbContext(options);
        }

        /// <summary>Adds an account and returns its id, for rows that reference an account.</summary>
        public async Task<Guid> AddAccountAsync()
        {
            Guid id = Guid.NewGuid();
            using (SvitloDbContext db = CreateContext())
            {
                db.Accounts.Add(new Account
                {
                    Id = id,
                    Login = "seeded",
                    NormalizedLogin = "SEEDED_" + id.ToString("N"),
                    PasswordHash = "not-a-real-hash",
                    CreatedAtUtc = DateTime.UtcNow,
                });
                await db.SaveChangesAsync();
            }

            return id;
        }

        public void Dispose()
        {
            _connection.Dispose();
        }
    }
}
