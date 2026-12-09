namespace Svitlo_Api.Data
{
    /// <summary>A registered account (FR-22). Stored in the <c>Users</c> table.</summary>
    public class Account
    {
        /// <summary>A random GUID created at registration. It never changes.</summary>
        public Guid Id { get; set; }

        /// <summary>The login as the user typed it at registration.</summary>
        public string Login { get; set; } = string.Empty;

        /// <summary>The login in upper case (invariant), used for the case-insensitive unique index.</summary>
        public string NormalizedLogin { get; set; } = string.Empty;

        /// <summary>The PBKDF2 hash from <c>PasswordHasher</c>. The password itself is stored nowhere.</summary>
        public string PasswordHash { get; set; } = string.Empty;

        public DateTime CreatedAtUtc { get; set; }

        /// <summary>Failed sign-ins since the last success or lockout (Q27).</summary>
        public int FailedSignInCount { get; set; }

        /// <summary>Sign-in is refused until this time (Q27).</summary>
        public DateTime? LockedUntilUtc { get; set; }
    }
}
