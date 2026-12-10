using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Svitlo_Api.Helpers
{
    /// <summary>Creates opaque refresh tokens and the hashes the server stores instead of them (Q26).</summary>
    public static class RefreshTokenHelper
    {
        public const int TokenBytes = 32;

        /// <summary>Returns a new token: 32 cryptographically random bytes, base64url-encoded.</summary>
        public static string Generate()
        {
            return Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        }

        /// <summary>Returns the lowercase hex SHA-256 hash of a token.</summary>
        public static string Hash(string token)
        {
            ArgumentNullException.ThrowIfNull(token);
            return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        }
    }
}
