namespace Svitlo_Api.Data
{
    /// <summary>
    /// One refresh token (Q26). Only the SHA-256 hash of the token is stored. All tokens rotated from one sign-in share
    /// a <see cref="SessionId"/>.
    /// </summary>
    public class RefreshToken
    {
        public long Id { get; set; }

        public Guid UserId { get; set; }

        public Guid SessionId { get; set; }

        /// <summary>The lowercase hex SHA-256 hash of the token.</summary>
        public string TokenHash { get; set; } = string.Empty;

        public DateTime CreatedAtUtc { get; set; }

        public DateTime ExpiresAtUtc { get; set; }

        /// <summary>When the token stopped working: used for rotation, signed out, or revoked by a password change or reuse.</summary>
        public DateTime? RevokedAtUtc { get; set; }

        /// <summary>
        /// When the token was exchanged for a new one. Presenting a used token again means it was copied, so every session of
        /// the account is revoked. A token that was only revoked (sign-out, password change) is simply refused.
        /// </summary>
        public DateTime? UsedAtUtc { get; set; }
    }
}
