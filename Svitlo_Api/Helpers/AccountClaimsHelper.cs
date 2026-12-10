using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Svitlo_Api.Helpers
{
    /// <summary>
    /// The access token claims that identify the caller. The account is always taken from here, never from a request body.
    /// </summary>
    public static class AccountClaimsHelper
    {
        public const string AccountId = JwtRegisteredClaimNames.Sub;

        public const string SessionId = JwtRegisteredClaimNames.Sid;

        /// <exception cref="InvalidOperationException">The principal has no valid account claim.</exception>
        public static Guid GetAccountId(this ClaimsPrincipal user)
        {
            return ReadGuid(user, AccountId);
        }

        /// <exception cref="InvalidOperationException">The principal has no valid session claim.</exception>
        public static Guid GetSessionId(this ClaimsPrincipal user)
        {
            return ReadGuid(user, SessionId);
        }

        private static Guid ReadGuid(ClaimsPrincipal user, string claimType)
        {
            string? value = user.FindFirstValue(claimType);
            if (!Guid.TryParse(value, out Guid id))
            {
                throw new InvalidOperationException("The access token has no valid '" + claimType + "' claim.");
            }

            return id;
        }
    }
}
