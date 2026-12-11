using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Svitlo_Api.Data;
using Svitlo_Api.Services;
using Svitlo_Api.Services.Interfaces;

namespace Svitlo_Api.Tests.TestInfrastructure
{
    /// <summary>
    /// Runs the real API in memory over HTTPS. By default it uses an in-memory SQLite database created from the model,
    /// with the schema check passed and the retention service off. <see cref="ForLocalDb"/> uses a migrated LocalDB
    /// database that is dropped on dispose.
    /// </summary>
    public sealed class SvitloApiFactory : WebApplicationFactory<Program>
    {
        /// <summary>A test-only signing key (48 bytes of 0x2A).</summary>
        public static readonly string SigningKey = Convert.ToBase64String(Enumerable.Repeat((byte)42, 48).ToArray());

        private const string LocalDbServer = "Server=(localdb)\\MSSQLLocalDB;Trusted_Connection=True;Database=";

        private readonly SqliteConnection? _sqlite;
        private readonly string? _localDbName;
        private readonly bool _realSchemaCheck;
        private readonly Dictionary<string, string?> _settings;

        public SvitloApiFactory()
            : this(null, false, null)
        {
        }

        private SvitloApiFactory(IReadOnlyDictionary<string, string?>? settings, bool realSchemaCheck, string? localDbName)
        {
            _realSchemaCheck = realSchemaCheck;
            _localDbName = localDbName;
            if (localDbName == null)
            {
                _sqlite = new SqliteConnection("DataSource=:memory:");
                _sqlite.Open();
            }

            _settings = new Dictionary<string, string?>
            {
                { "ConnectionStrings:Svitlo", "Server=test-sql;Database=SvitloTests" },
                { JwtSigningKey.ConfigurationKey, SigningKey },
                { "RateLimits:SubmitPerMinute", "1000" },
                { "RateLimits:SignInPerMinute", "1000" },
                { "RateLimits:RegisterPerHour", "1000" },
                { "RateLimits:AskPerMinute", "1000" },
                { "RateLimits:AskPerAccountPerDay", "1000" },
                { "RateLimits:AskServerPerMinute", "1000" },
                { "RateLimits:AskServerPerDay", "1000" },
                { "Anthropic:ApiKey", string.Empty },
            };
            if (settings != null)
            {
                foreach (KeyValuePair<string, string?> setting in settings)
                {
                    _settings[setting.Key] = setting.Value;
                }
            }

            ClientOptions.BaseAddress = new Uri("https://localhost/");
        }

        /// <summary>An API on SQLite with extra or replaced configuration values.</summary>
        public static SvitloApiFactory WithSettings(IReadOnlyDictionary<string, string?> settings)
        {
            return new SvitloApiFactory(settings, false, null);
        }

        /// <summary>An API on SQLite that runs the real schema check, which fails because the database has no migrations.</summary>
        public static SvitloApiFactory WithRealSchemaCheck()
        {
            return new SvitloApiFactory(null, true, null);
        }

        /// <summary>An API on a new, migrated LocalDB database with the real schema check.</summary>
        public static SvitloApiFactory ForLocalDb()
        {
            return new SvitloApiFactory(null, true, "SvitloTests_" + Guid.NewGuid().ToString("N"));
        }

        /// <summary>When set before the first request, replaces the Claude model (FR-32), so no test calls Anthropic.</summary>
        public IAskModel? AskModel { get; set; }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(_settings));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<SvitloDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<SvitloDbContext>>();
                if (_sqlite != null)
                {
                    services.AddDbContext<SvitloDbContext>(options => options.UseSqlite(_sqlite));
                }
                else
                {
                    services.AddDbContext<SvitloDbContext>(options => options.UseSqlServer(LocalDbServer + _localDbName));
                }

                if (!_realSchemaCheck)
                {
                    services.RemoveAll<ISchemaVerifier>();
                    services.AddSingleton<ISchemaVerifier, AlwaysCurrentSchemaVerifier>();
                }

                if (AskModel != null)
                {
                    services.RemoveAll<IAskModel>();
                    services.AddSingleton(AskModel);
                }

                ServiceDescriptor pruning = services.Single(
                    descriptor => descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType == typeof(RetentionPruningService));
                services.Remove(pruning);
            });
        }

        protected override IHost CreateHost(IHostBuilder builder)
        {
            IHost host = base.CreateHost(builder);
            using (IServiceScope scope = host.Services.CreateScope())
            {
                SvitloDbContext db = scope.ServiceProvider.GetRequiredService<SvitloDbContext>();
                if (_sqlite != null)
                {
                    db.Database.EnsureCreated();
                }
                else
                {
                    db.Database.Migrate();
                }
            }

            return host;
        }

        /// <summary>Runs an action against the API's database.</summary>
        public async Task<T> QueryDatabaseAsync<T>(Func<SvitloDbContext, Task<T>> query)
        {
            using (IServiceScope scope = Services.CreateScope())
            {
                return await query(scope.ServiceProvider.GetRequiredService<SvitloDbContext>());
            }
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (!disposing)
            {
                return;
            }

            _sqlite?.Dispose();
            if (_localDbName != null)
            {
                DbContextOptions<SvitloDbContext> options = new DbContextOptionsBuilder<SvitloDbContext>()
                    .UseSqlServer(LocalDbServer + _localDbName)
                    .Options;
                using (SvitloDbContext db = new SvitloDbContext(options))
                {
                    db.Database.EnsureDeleted();
                }
            }
        }
    }
}
