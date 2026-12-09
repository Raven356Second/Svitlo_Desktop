using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;

namespace Svitlo_Api.Services
{
    /// <summary>
    /// The HMAC key that signs access tokens. It comes from <c>Jwt:SigningKey</c> (an environment variable or user
    /// secrets, never a committed file). Only Development may run without one.
    /// </summary>
    public sealed class JwtSigningKey
    {
        public const string ConfigurationKey = "Jwt:SigningKey";

        public const int MinimumKeyBytes = 32;

        public JwtSigningKey(SymmetricSecurityKey key)
        {
            Key = key;
        }

        public SymmetricSecurityKey Key { get; }

        /// <exception cref="InvalidOperationException">The key is missing outside Development, not base64, or too short.</exception>
        public static JwtSigningKey FromConfiguration(IConfiguration configuration, IHostEnvironment environment, ILogger logger)
        {
            string? configured = configuration[ConfigurationKey];
            if (string.IsNullOrWhiteSpace(configured))
            {
                if (!environment.IsDevelopment())
                {
                    throw new InvalidOperationException(
                        ConfigurationKey + " is not configured. Set the Jwt__SigningKey environment variable; see docs/operations.md.");
                }

                logger.LogWarning("{Key} is not configured, so a random key is used for this process. Access tokens stop working after a restart.", ConfigurationKey);
                return new JwtSigningKey(new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(64)));
            }

            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(configured);
            }
            catch (FormatException)
            {
                throw new InvalidOperationException(ConfigurationKey + " is not valid base64.");
            }

            if (bytes.Length < MinimumKeyBytes)
            {
                throw new InvalidOperationException(ConfigurationKey + " must be at least " + MinimumKeyBytes + " bytes.");
            }

            return new JwtSigningKey(new SymmetricSecurityKey(bytes));
        }
    }
}
