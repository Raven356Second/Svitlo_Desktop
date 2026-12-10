using System.Text.RegularExpressions;

namespace Svitlo_Api.Helpers
{
    /// <summary>The login and password rules (Q27).</summary>
    public static class CredentialRulesHelper
    {
        public const int MinPasswordLength = 8;

        public const int MaxPasswordLength = 128;

        public const string LoginRule = "The login must be 3–32 characters: letters A–Z, digits, '.', '_' or '-'.";

        public static readonly string PasswordRule = "The password must be " + MinPasswordLength + "–" + MaxPasswordLength + " characters.";

        private static readonly Regex LoginPattern = new Regex("^[A-Za-z0-9._-]{3,32}$", RegexOptions.CultureInvariant);

        /// <summary>Returns the broken rule, or null when the login is valid.</summary>
        public static string? ValidateLogin(string? login)
        {
            if (login == null || !LoginPattern.IsMatch(login))
            {
                return LoginRule;
            }

            return null;
        }

        /// <summary>Returns the broken rule, or null when the password is valid.</summary>
        public static string? ValidatePassword(string? password)
        {
            if (password == null || password.Length < MinPasswordLength || password.Length > MaxPasswordLength)
            {
                return PasswordRule;
            }

            return null;
        }

        /// <summary>Returns the form used for the case-insensitive uniqueness of logins.</summary>
        public static string Normalize(string login)
        {
            return login.ToUpperInvariant();
        }
    }
}
