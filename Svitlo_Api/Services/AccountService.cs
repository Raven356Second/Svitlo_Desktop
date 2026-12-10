using System.Linq.Expressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using Svitlo_Api.Data;
using Svitlo_Api.Dto;
using Svitlo_Api.Helpers;
using Svitlo_Contracts.Auth;

namespace Svitlo_Api.Services
{
    /// <summary>
    /// Registration, sign-in, token refresh, sign-out, password change and administrator reset
    /// (FR-22, FR-23, FR-24, FR-27, FR-28, FR-29, Q26, Q27). Passwords and tokens are never logged.
    /// </summary>
    public sealed class AccountService
    {
        public const int MaxFailedSignIns = 5;

        private const string CurrentPasswordIncorrect = "The current password is incorrect.";

        private const string TooManyAttempts = "Too many wrong passwords. Try again in 15 minutes.";

        public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

        /// <summary>
        /// A used refresh token presented again within this window is refused without the reuse penalty, because it is
        /// most likely the client retrying after a lost response (FR-29).
        /// </summary>
        public static readonly TimeSpan RetryGrace = TimeSpan.FromSeconds(60);

        /// <summary>Verified against when the login is unknown, so the response time does not reveal whether it exists.</summary>
        private static readonly Lazy<string> TimingHash = new Lazy<string>(
            () => new PasswordHasher<Account>().HashPassword(new Account(), Guid.NewGuid().ToString()));

        private readonly SvitloDbContext _db;
        private readonly IPasswordHasher<Account> _hasher;
        private readonly AccessTokenIssuer _issuer;
        private readonly JwtOptions _jwt;
        private readonly TimeProvider _time;
        private readonly ILogger<AccountService> _logger;

        public AccountService(
            SvitloDbContext db,
            IPasswordHasher<Account> hasher,
            AccessTokenIssuer issuer,
            IOptions<JwtOptions> jwt,
            TimeProvider time,
            ILogger<AccountService> logger)
        {
            _db = db;
            _hasher = hasher;
            _issuer = issuer;
            _jwt = jwt.Value;
            _time = time;
            _logger = logger;
        }

        /// <summary>Creates an account with a random GUID and signs it in.</summary>
        public async Task<AuthOutcome> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
        {
            string? error = CredentialRulesHelper.ValidateLogin(request.Login) ?? CredentialRulesHelper.ValidatePassword(request.Password);
            if (error != null)
            {
                return AuthOutcome.Invalid(error);
            }

            string normalizedLogin = CredentialRulesHelper.Normalize(request.Login);
            if (await _db.Accounts.AnyAsync(account => account.NormalizedLogin == normalizedLogin, cancellationToken))
            {
                return AuthOutcome.Taken();
            }

            Account account = new Account
            {
                Id = Guid.NewGuid(),
                Login = request.Login,
                NormalizedLogin = normalizedLogin,
                CreatedAtUtc = Now(),
            };
            account.PasswordHash = _hasher.HashPassword(account, request.Password);
            _db.Accounts.Add(account);
            TokenResponse tokens = StartSession(account.Id, Guid.NewGuid());

            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                _db.ChangeTracker.Clear();
                if (await _db.Accounts.AnyAsync(existing => existing.NormalizedLogin == normalizedLogin, cancellationToken))
                {
                    return AuthOutcome.Taken();
                }

                throw;
            }

            _logger.LogInformation("Registered account {AccountId}.", account.Id);
            return AuthOutcome.Succeeded(tokens);
        }

        /// <summary>
        /// Checks the password and starts a session. Unknown, wrong and locked credentials all give the same result.
        /// </summary>
        public async Task<AuthOutcome> SignInAsync(SignInRequest request, CancellationToken cancellationToken)
        {
            string password = request.Password ?? string.Empty;
            Account? account = null;
            if (CredentialRulesHelper.ValidateLogin(request.Login) == null)
            {
                string normalizedLogin = CredentialRulesHelper.Normalize(request.Login);
                account = await _db.Accounts.FirstOrDefaultAsync(candidate => candidate.NormalizedLogin == normalizedLogin, cancellationToken);
            }

            if (account == null)
            {
                _hasher.VerifyHashedPassword(new Account(), TimingHash.Value, password);
                _logger.LogInformation("Failed sign-in for an unknown login.");
                return AuthOutcome.Rejected();
            }

            if (!await TryReserveAttemptAsync(account.Id, cancellationToken))
            {
                _hasher.VerifyHashedPassword(new Account(), TimingHash.Value, password);
                _logger.LogWarning("Refused sign-in for locked account {AccountId}.", account.Id);
                return AuthOutcome.Rejected();
            }

            PasswordVerificationResult result = _hasher.VerifyHashedPassword(account, account.PasswordHash, password);
            if (result == PasswordVerificationResult.Failed)
            {
                _logger.LogInformation("Failed sign-in for account {AccountId}.", account.Id);
                return AuthOutcome.Rejected();
            }

            if (result == PasswordVerificationResult.SuccessRehashNeeded)
            {
                account.PasswordHash = _hasher.HashPassword(account, password);
            }

            TokenResponse tokens = StartSession(account.Id, Guid.NewGuid());
            await using (IDbContextTransaction transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
            {
                await _db.SaveChangesAsync(cancellationToken);
                await ClearAttemptsAsync(account.Id, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            _logger.LogInformation("Account {AccountId} signed in.", account.Id);
            return AuthOutcome.Succeeded(tokens);
        }

        /// <summary>
        /// Exchanges a refresh token for new tokens in the same session. The used token is revoked. Presenting a used token
        /// again after <see cref="RetryGrace"/> revokes every token of the account (Q26); a token revoked by sign-out or a
        /// password change, or a used one within the grace window, is only refused.
        /// </summary>
        public async Task<AuthOutcome> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken)
        {
            RefreshToken? token = await FindTokenAsync(request.RefreshToken, cancellationToken);
            if (token == null)
            {
                return AuthOutcome.Rejected();
            }

            DateTime now = Now();
            if (token.UsedAtUtc != null)
            {
                await HandleUsedTokenAsync(token.UserId, token.UsedAtUtc.Value, now, cancellationToken);
                return AuthOutcome.Rejected();
            }

            if (token.RevokedAtUtc != null || token.ExpiresAtUtc <= now)
            {
                return AuthOutcome.Rejected();
            }

            await using (IDbContextTransaction transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
            {
                int claimed = await _db.RefreshTokens
                    .Where(candidate => candidate.Id == token.Id && candidate.RevokedAtUtc == null)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(candidate => candidate.RevokedAtUtc, now)
                            .SetProperty(candidate => candidate.UsedAtUtc, now),
                        cancellationToken);
                if (claimed == 0)
                {
                    // Another request used or revoked the token in the meantime, so this one is refused.
                    return AuthOutcome.Rejected();
                }

                TokenResponse tokens = StartSession(token.UserId, token.SessionId);
                await _db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return AuthOutcome.Succeeded(tokens);
            }
        }

        /// <summary>Revokes every token of the presented token's session. Unknown tokens are ignored.</summary>
        public async Task SignOutAsync(SignOutRequest request, CancellationToken cancellationToken)
        {
            RefreshToken? token = await FindTokenAsync(request.RefreshToken, cancellationToken);
            if (token == null)
            {
                return;
            }

            await RevokeTokensAsync(candidate => candidate.SessionId == token.SessionId, cancellationToken);
            _logger.LogInformation("Account {AccountId} signed out.", token.UserId);
        }

        /// <summary>
        /// Changes the password after checking the current one, keeps the account GUID, and revokes the refresh tokens of
        /// every other session (FR-27). A wrong current password counts towards the lockout like a failed sign-in.
        /// </summary>
        public async Task<AuthOutcome> ChangePasswordAsync(
            Guid accountId,
            Guid sessionId,
            ChangePasswordRequest request,
            CancellationToken cancellationToken)
        {
            // Checked first, so an invalid new password does not use up a password attempt.
            string? error = CredentialRulesHelper.ValidatePassword(request.NewPassword);
            if (error != null)
            {
                return AuthOutcome.Invalid(error);
            }

            Account? account = await _db.Accounts.FirstOrDefaultAsync(candidate => candidate.Id == accountId, cancellationToken);
            if (account == null)
            {
                return AuthOutcome.Rejected();
            }

            if (!await TryReserveAttemptAsync(account.Id, cancellationToken))
            {
                _logger.LogWarning("Refused a password change for locked account {AccountId}.", account.Id);
                return AuthOutcome.Invalid(TooManyAttempts);
            }

            PasswordVerificationResult result = _hasher.VerifyHashedPassword(account, account.PasswordHash, request.CurrentPassword ?? string.Empty);
            if (result == PasswordVerificationResult.Failed)
            {
                _logger.LogInformation("Password change with a wrong current password for account {AccountId}.", account.Id);
                return AuthOutcome.Invalid(CurrentPasswordIncorrect);
            }

            account.PasswordHash = _hasher.HashPassword(account, request.NewPassword);
            await using (IDbContextTransaction transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
            {
                await _db.SaveChangesAsync(cancellationToken);
                await ClearAttemptsAsync(account.Id, cancellationToken);
                await RevokeTokensAsync(token => token.UserId == account.Id && token.SessionId != sessionId, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            _logger.LogInformation("Account {AccountId} changed its password; other sessions were signed out.", account.Id);
            return AuthOutcome.Succeeded(null);
        }

        /// <summary>
        /// Sets a new password for a login, clears any lockout and revokes every refresh token of the account (FR-28).
        /// Returns <see cref="AuthStatus.InvalidCredentials"/> when no account has the login.
        /// </summary>
        public async Task<AuthOutcome> ResetPasswordAsync(string login, string newPassword, CancellationToken cancellationToken)
        {
            string? error = CredentialRulesHelper.ValidatePassword(newPassword);
            if (error != null)
            {
                return AuthOutcome.Invalid(error);
            }

            if (CredentialRulesHelper.ValidateLogin(login) != null)
            {
                return AuthOutcome.Rejected();
            }

            string normalizedLogin = CredentialRulesHelper.Normalize(login);
            Account? account = await _db.Accounts.FirstOrDefaultAsync(candidate => candidate.NormalizedLogin == normalizedLogin, cancellationToken);
            if (account == null)
            {
                return AuthOutcome.Rejected();
            }

            account.PasswordHash = _hasher.HashPassword(account, newPassword);
            await using (IDbContextTransaction transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
            {
                await _db.SaveChangesAsync(cancellationToken);
                await ClearAttemptsAsync(account.Id, cancellationToken);
                await RevokeTokensAsync(token => token.UserId == account.Id, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            _logger.LogWarning("An administrator reset the password of account {AccountId}; all sessions were signed out.", account.Id);
            return AuthOutcome.Succeeded(null);
        }

        /// <summary>
        /// Reserves one password attempt in the database before the password is checked, so requests running in parallel
        /// cannot get more than <see cref="MaxFailedSignIns"/> checks per lockout (Q27). Returns false, and the password must
        /// not be checked, when the account is locked or its attempts are used up. The reservation that uses up the attempts
        /// locks the account; a correct password clears the count and the lock (<see cref="ClearAttemptsAsync"/>).
        /// </summary>
        private async Task<bool> TryReserveAttemptAsync(Guid accountId, CancellationToken cancellationToken)
        {
            DateTime now = Now();
            int reserved = await _db.Accounts
                .Where(account => account.Id == accountId
                    && (account.LockedUntilUtc == null || account.LockedUntilUtc <= now)
                    && account.FailedSignInCount < MaxFailedSignIns)
                .ExecuteUpdateAsync(setters => setters.SetProperty(account => account.FailedSignInCount, account => account.FailedSignInCount + 1), cancellationToken);

            // Runs even when nothing was reserved, so a count left at the maximum by an interrupted request still locks.
            DateTime lockedUntil = now.Add(LockoutDuration);
            int locked = await _db.Accounts
                .Where(account => account.Id == accountId
                    && (account.LockedUntilUtc == null || account.LockedUntilUtc <= now)
                    && account.FailedSignInCount >= MaxFailedSignIns)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(account => account.FailedSignInCount, 0)
                        .SetProperty(account => account.LockedUntilUtc, lockedUntil),
                    cancellationToken);
            if (locked > 0)
            {
                _logger.LogWarning("Locked account {AccountId} after {Count} password attempts.", accountId, MaxFailedSignIns);
            }

            return reserved > 0;
        }

        /// <summary>Clears the attempt count and any lock after a correct password.</summary>
        private async Task ClearAttemptsAsync(Guid accountId, CancellationToken cancellationToken)
        {
            await _db.Accounts
                .Where(account => account.Id == accountId)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(account => account.FailedSignInCount, 0)
                        .SetProperty(account => account.LockedUntilUtc, (DateTime?)null),
                    cancellationToken);
        }

        /// <summary>Refuses a used token; after the grace window it is treated as stolen and every session is revoked.</summary>
        private async Task HandleUsedTokenAsync(Guid accountId, DateTime usedAtUtc, DateTime now, CancellationToken cancellationToken)
        {
            if (now - usedAtUtc <= RetryGrace)
            {
                _logger.LogInformation("A refresh token of account {AccountId} was presented again within the retry window.", accountId);
                return;
            }

            await RevokeTokensAsync(token => token.UserId == accountId, cancellationToken);
            _logger.LogWarning("A used refresh token was presented again; all sessions of account {AccountId} were signed out.", accountId);
        }

        private async Task<RefreshToken?> FindTokenAsync(string? rawToken, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(rawToken))
            {
                return null;
            }

            string tokenHash = RefreshTokenHelper.Hash(rawToken);
            return await _db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.TokenHash == tokenHash, cancellationToken);
        }

        /// <summary>Revokes every not yet revoked token that matches the filter.</summary>
        private async Task RevokeTokensAsync(Expression<Func<RefreshToken, bool>> filter, CancellationToken cancellationToken)
        {
            DateTime now = Now();
            await _db.RefreshTokens
                .Where(filter)
                .Where(token => token.RevokedAtUtc == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAtUtc, now), cancellationToken);
        }

        /// <summary>Adds a new refresh token for the session to the context (the caller saves) and issues an access token.</summary>
        private TokenResponse StartSession(Guid accountId, Guid sessionId)
        {
            DateTime now = Now();
            DateTime refreshExpires = now.AddDays(_jwt.RefreshTokenDays);
            string refreshToken = RefreshTokenHelper.Generate();
            _db.RefreshTokens.Add(new RefreshToken
            {
                UserId = accountId,
                SessionId = sessionId,
                TokenHash = RefreshTokenHelper.Hash(refreshToken),
                CreatedAtUtc = now,
                ExpiresAtUtc = refreshExpires,
            });

            AccessToken accessToken = _issuer.Issue(accountId, sessionId);
            return new TokenResponse(accessToken.Value, accessToken.ExpiresAtUtc, refreshToken, new DateTimeOffset(refreshExpires));
        }

        private DateTime Now()
        {
            return _time.GetUtcNow().UtcDateTime;
        }
    }
}
