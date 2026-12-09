using System.Collections.Concurrent;
using Microsoft.AspNetCore.Identity;
using Svitlo_Api.Data;

namespace Svitlo_Api.Tests.TestInfrastructure
{
    /// <summary>
    /// The real <see cref="PasswordHasher{TUser}"/>, counting for each account how many times a password was checked
    /// against its hash. Timing-only checks against a throwaway account (empty Id) are not counted.
    /// </summary>
    public sealed class CountingPasswordHasher : IPasswordHasher<Account>
    {
        private readonly PasswordHasher<Account> _inner = new PasswordHasher<Account>();
        private readonly ConcurrentDictionary<Guid, int> _checks = new ConcurrentDictionary<Guid, int>();

        public string HashPassword(Account user, string password)
        {
            return _inner.HashPassword(user, password);
        }

        public PasswordVerificationResult VerifyHashedPassword(Account user, string hashedPassword, string providedPassword)
        {
            if (user.Id != Guid.Empty)
            {
                _checks.AddOrUpdate(user.Id, 1, (_, count) => count + 1);
            }

            return _inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }

        /// <summary>How many times a password was checked against the account's hash.</summary>
        public int ChecksFor(Guid accountId)
        {
            return _checks.TryGetValue(accountId, out int count) ? count : 0;
        }
    }
}
