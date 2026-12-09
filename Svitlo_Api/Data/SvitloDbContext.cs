using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Svitlo_Api.Data
{
    /// <summary>The API's database: accounts, tokens, settings and the shared schedule versions.</summary>
    public class SvitloDbContext : DbContext
    {
        public SvitloDbContext(DbContextOptions<SvitloDbContext> options)
            : base(options)
        {
        }

        public DbSet<Account> Accounts => Set<Account>();

        public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

        public DbSet<UserSetting> UserSettings => Set<UserSetting>();

        public DbSet<ScheduleSnapshot> ScheduleSnapshots => Set<ScheduleSnapshot>();

        public DbSet<SnapshotInterval> ShutdownIntervals => Set<SnapshotInterval>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Account>(account =>
            {
                account.ToTable("Users");
                account.HasKey(a => a.Id);
                account.Property(a => a.Id).ValueGeneratedNever();
                account.Property(a => a.Login).HasMaxLength(32).IsRequired();
                account.Property(a => a.NormalizedLogin).HasMaxLength(32).IsRequired();
                account.Property(a => a.PasswordHash).HasMaxLength(256).IsRequired();
                account.HasIndex(a => a.NormalizedLogin).IsUnique();
            });

            modelBuilder.Entity<RefreshToken>(token =>
            {
                token.ToTable("RefreshTokens");
                token.HasKey(t => t.Id);
                token.Property(t => t.TokenHash).HasMaxLength(64).IsFixedLength().IsUnicode(false).IsRequired();
                token.HasIndex(t => t.TokenHash).IsUnique();
                token.HasIndex(t => t.UserId);
                token.HasIndex(t => t.SessionId);
                token.HasIndex(t => t.ExpiresAtUtc);
                token.HasOne<Account>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<UserSetting>(setting =>
            {
                setting.ToTable("UserSettings");
                setting.HasKey(s => s.Id);
                setting.Property(s => s.Key).HasMaxLength(64).IsRequired();
                setting.Property(s => s.Value).HasMaxLength(256).IsRequired();
                setting.HasIndex(s => new { s.UserId, s.Key }).IsUnique();
                setting.HasOne<Account>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ScheduleSnapshot>(snapshot =>
            {
                snapshot.ToTable("ScheduleSnapshots");
                snapshot.HasKey(s => s.Id);
                snapshot.Property(s => s.Queue).HasMaxLength(8).IsUnicode(false).IsRequired();
                snapshot.Property(s => s.ContentHash).HasMaxLength(64).IsFixedLength().IsUnicode(false).IsRequired();
                snapshot.Property(s => s.RecordedAtUtc)
                    .HasDefaultValueSql(Database.IsSqlServer() ? "SYSUTCDATETIME()" : "CURRENT_TIMESTAMP")
                    .ValueGeneratedOnAdd();
                snapshot.HasIndex(s => new { s.Queue, s.ScheduleDate, s.Version }).IsUnique();
                snapshot.HasIndex(s => s.ScheduleDate);
                snapshot.HasOne<Account>().WithMany().HasForeignKey(s => s.CreatedByUserId).OnDelete(DeleteBehavior.SetNull);
                snapshot.HasMany(s => s.Intervals).WithOne().HasForeignKey(i => i.SnapshotId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<SnapshotInterval>(interval =>
            {
                interval.ToTable("ShutdownIntervals");
                interval.HasKey(i => i.Id);
            });

            MarkUtcProperties(modelBuilder);
        }

        /// <summary>
        /// Reads every <c>*Utc</c> column back as <see cref="DateTimeKind.Utc"/>; the database does not store the kind.
        /// </summary>
        private static void MarkUtcProperties(ModelBuilder modelBuilder)
        {
            ValueConverter<DateTime, DateTime> utc = new ValueConverter<DateTime, DateTime>(
                value => value,
                value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
            ValueConverter<DateTime?, DateTime?> nullableUtc = new ValueConverter<DateTime?, DateTime?>(
                value => value,
                value => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : value);

            foreach (IMutableEntityType entityType in modelBuilder.Model.GetEntityTypes())
            {
                foreach (IMutableProperty property in entityType.GetProperties())
                {
                    if (!property.Name.EndsWith("Utc", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (property.ClrType == typeof(DateTime))
                    {
                        property.SetValueConverter(utc);
                    }
                    else if (property.ClrType == typeof(DateTime?))
                    {
                        property.SetValueConverter(nullableUtc);
                    }
                }
            }
        }
    }
}
