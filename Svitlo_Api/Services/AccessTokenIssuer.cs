using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Svitlo_Api.Dto;
using Svitlo_Api.Helpers;

namespace Svitlo_Api.Services
{
    /// <summary>Creates the short-lived JWT access tokens (Q26).</summary>
    public sealed class AccessTokenIssuer
    {
        private readonly JsonWebTokenHandler _handler = new JsonWebTokenHandler();
        private readonly JwtSigningKey _signingKey;
        private readonly JwtOptions _options;
        private readonly TimeProvider _time;

        public AccessTokenIssuer(JwtSigningKey signingKey, IOptions<JwtOptions> options, TimeProvider time)
        {
            _signingKey = signingKey;
            _options = options.Value;
            _time = time;
        }

        /// <summary>Issues a token for the account (<c>sub</c>) and session (<c>sid</c>).</summary>
        public AccessToken Issue(Guid accountId, Guid sessionId)
        {
            DateTime now = _time.GetUtcNow().UtcDateTime;
            DateTime expires = now.AddMinutes(_options.AccessTokenMinutes);
            SecurityTokenDescriptor descriptor = new SecurityTokenDescriptor
            {
                Issuer = _options.Issuer,
                Audience = _options.Audience,
                IssuedAt = now,
                NotBefore = now,
                Expires = expires,
                Claims = new Dictionary<string, object>
                {
                    { AccountClaimsHelper.AccountId, accountId.ToString() },
                    { AccountClaimsHelper.SessionId, sessionId.ToString() },
                    { JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString() },
                },
                SigningCredentials = new SigningCredentials(_signingKey.Key, SecurityAlgorithms.HmacSha256),
            };

            return new AccessToken(_handler.CreateToken(descriptor), new DateTimeOffset(expires));
        }
    }
}
