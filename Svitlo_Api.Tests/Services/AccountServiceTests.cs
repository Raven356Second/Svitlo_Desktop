using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Tokens;
using Svitlo_Api.Data;
using Svitlo_Api.Dto;
using Svitlo_Api.Services;
using Svitlo_Api.Tests.TestInfrastructure;
using Svitlo_Contracts.Auth;

namespace Svitlo_Api.Tests.Services
{
    /// <summary>Account rules that depend on time or have no endpoint, tested on the service with a fake clock.</summary>
    public class AccountServiceTests
    {
        private const string Login = "carol_admin";

        private static AccountService CreateService(SvitloDbContext db, TimeProvider time)
        {
            JwtSigningKey key = new JwtSigningKey(new SymmetricSecurityKey(Convert.FromBase64String(SvitloApiFactory.SigningKey)));
            IOptions<JwtOptions> options = Options.Create(new JwtOptions());
            return new AccountService(
                db,
                new PasswordHasher<Account>(),
                new AccessTokenIssuer(key, options, time),
                options,
                time,
                NullLogger<AccountService>.Instance);
        }

        private static async Task<AuthStatus> SignInAsync(SqliteTestDatabase database, TimeProvider time, string password)
        {
            using (SvitloDbContext db = database.CreateContext())
            {
                return (await CreateService(db, time).SignInAsync(new SignInRequest(Login, password), CancellationToken.None)).Status;
            }
        }

        private static async Task RegisterAsync(SqliteTestDatabase database, TimeProvider time)
        {
            using (SvitloDbContext db = database.CreateContext())
            {
                AuthOutcome outcome = await CreateService(db, time).RegisterAsync(new RegisterRequest(Login, ApiTestClient.Password), CancellationToken.None);
                Assert.Equal(AuthStatus.Success, outcome.Status);
            }
        }

        private static async Task LockAsync(SqliteTestDatabase database, TimeProvider time)
        {
            for (int attempt = 0; attempt < AccountService.MaxFailedSignIns; attempt++)
            {
                await SignInAsync(database, time, "wrong password!");
            }
        }

        [Fact(DisplayName = "Lets a locked account sign in again once the 15-minute lockout has passed")]
        public async Task SignIn_AfterLockout_Succeeds()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                FakeTimeProvider time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero));
                await RegisterAsync(database, time);
                await LockAsync(database, time);

                AuthStatus whileLocked = await SignInAsync(database, time, ApiTestClient.Password);
                time.Advance(TimeSpan.FromMinutes(15).Add(TimeSpan.FromSeconds(1)));
                AuthStatus afterLockout = await SignInAsync(database, time, ApiTestClient.Password);

                Assert.Equal(AuthStatus.InvalidCredentials, whileLocked);
                Assert.Equal(AuthStatus.Success, afterLockout);
            }
        }

        [Fact(DisplayName = "Rejects a refresh token after its 30 days have passed")]
        public async Task Refresh_AfterExpiry_IsRejected()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                FakeTimeProvider time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero));
                TokenResponse tokens;
                using (SvitloDbContext db = database.CreateContext())
                {
                    tokens = (await CreateService(db, time).RegisterAsync(new RegisterRequest(Login, ApiTestClient.Password), CancellationToken.None)).Tokens!;
                }

                time.Advance(TimeSpan.FromDays(30).Add(TimeSpan.FromSeconds(1)));
                AuthOutcome outcome;
                using (SvitloDbContext db = database.CreateContext())
                {
                    outcome = await CreateService(db, time).RefreshAsync(new RefreshRequest(tokens.RefreshToken), CancellationToken.None);
                }

                Assert.Equal(AuthStatus.InvalidCredentials, outcome.Status);
            }
        }

        [Fact(DisplayName = "Signs out every session of the account when a used refresh token comes back after the retry window")]
        public async Task Refresh_UsedTokenAfterGrace_RevokesAllSessions()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                FakeTimeProvider time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero));
                TokenResponse first;
                TokenResponse otherSession;
                TokenResponse rotated;
                using (SvitloDbContext db = database.CreateContext())
                {
                    AccountService service = CreateService(db, time);
                    first = (await service.RegisterAsync(new RegisterRequest(Login, ApiTestClient.Password), CancellationToken.None)).Tokens!;
                    otherSession = (await service.SignInAsync(new SignInRequest(Login, ApiTestClient.Password), CancellationToken.None)).Tokens!;
                    rotated = (await service.RefreshAsync(new RefreshRequest(first.RefreshToken), CancellationToken.None)).Tokens!;
                }

                time.Advance(AccountService.RetryGrace.Add(TimeSpan.FromSeconds(1)));
                using (SvitloDbContext db = database.CreateContext())
                {
                    AccountService service = CreateService(db, time);
                    Assert.Equal(AuthStatus.InvalidCredentials, (await service.RefreshAsync(new RefreshRequest(first.RefreshToken), CancellationToken.None)).Status);
                    Assert.Equal(AuthStatus.InvalidCredentials, (await service.RefreshAsync(new RefreshRequest(rotated.RefreshToken), CancellationToken.None)).Status);
                    Assert.Equal(AuthStatus.InvalidCredentials, (await service.RefreshAsync(new RefreshRequest(otherSession.RefreshToken), CancellationToken.None)).Status);
                }
            }
        }

        [Fact(DisplayName = "Locks an account whose attempt count was left at the maximum without a lock, and refuses the correct password")]
        public async Task SignIn_CountLeftAtMaximum_LocksAccount()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                TimeProvider time = TimeProvider.System;
                await RegisterAsync(database, time);
                using (SvitloDbContext db = database.CreateContext())
                {
                    await db.Accounts.ExecuteUpdateAsync(setters => setters.SetProperty(account => account.FailedSignInCount, AccountService.MaxFailedSignIns));
                }

                AuthStatus status = await SignInAsync(database, time, ApiTestClient.Password);

                Assert.Equal(AuthStatus.InvalidCredentials, status);
                using (SvitloDbContext db = database.CreateContext())
                {
                    Account account = await db.Accounts.SingleAsync();
                    Assert.Equal(0, account.FailedSignInCount);
                    Assert.True(account.LockedUntilUtc > DateTime.UtcNow);
                }
            }
        }

        [Fact(DisplayName = "Counts wrong current passwords on password change towards the sign-in lockout")]
        public async Task ChangePassword_WrongCurrentFiveTimes_LocksAccount()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                TimeProvider time = TimeProvider.System;
                await RegisterAsync(database, time);
                Guid accountId;
                using (SvitloDbContext db = database.CreateContext())
                {
                    accountId = await db.Accounts.Select(account => account.Id).SingleAsync();
                }

                for (int attempt = 0; attempt < AccountService.MaxFailedSignIns; attempt++)
                {
                    using (SvitloDbContext db = database.CreateContext())
                    {
                        AuthOutcome outcome = await CreateService(db, time).ChangePasswordAsync(
                            accountId,
                            Guid.NewGuid(),
                            new ChangePasswordRequest("not my password", "a brand new password"),
                            CancellationToken.None);
                        Assert.Equal(AuthStatus.InvalidInput, outcome.Status);
                    }
                }

                Assert.Equal(AuthStatus.InvalidCredentials, await SignInAsync(database, time, ApiTestClient.Password));
            }
        }

        [Fact(DisplayName = "Resets a password for an administrator, clearing the lockout and signing out every session")]
        public async Task ResetPassword_ExistingLogin_ResetsAndRevokes()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                TimeProvider time = TimeProvider.System;
                await RegisterAsync(database, time);
                await SignInAsync(database, time, ApiTestClient.Password);
                await LockAsync(database, time);

                AuthOutcome outcome;
                using (SvitloDbContext db = database.CreateContext())
                {
                    outcome = await CreateService(db, time).ResetPasswordAsync("CAROL_ADMIN", "reset by the admin", CancellationToken.None);
                }

                Assert.Equal(AuthStatus.Success, outcome.Status);
                using (SvitloDbContext db = database.CreateContext())
                {
                    Assert.Equal(2, await db.RefreshTokens.CountAsync());
                    Assert.True(await db.RefreshTokens.AllAsync(token => token.RevokedAtUtc != null));
                }

                Assert.Equal(AuthStatus.InvalidCredentials, await SignInAsync(database, time, ApiTestClient.Password));
                Assert.Equal(AuthStatus.Success, await SignInAsync(database, time, "reset by the admin"));
            }
        }

        [Fact(DisplayName = "Refuses an administrator reset for an unknown login or a too-short password")]
        public async Task ResetPassword_UnknownLoginOrShortPassword_Fails()
        {
            using (SqliteTestDatabase database = new SqliteTestDatabase())
            {
                await RegisterAsync(database, TimeProvider.System);

                using (SvitloDbContext db = database.CreateContext())
                {
                    AccountService service = CreateService(db, TimeProvider.System);
                    Assert.Equal(AuthStatus.InvalidCredentials, (await service.ResetPasswordAsync("nobody_here", "long enough password", CancellationToken.None)).Status);
                    Assert.Equal(AuthStatus.InvalidInput, (await service.ResetPasswordAsync(Login, "short", CancellationToken.None)).Status);
                }
            }
        }
    }
}
