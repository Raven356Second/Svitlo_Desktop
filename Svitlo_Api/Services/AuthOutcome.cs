using Svitlo_Contracts.Auth;

namespace Svitlo_Api.Services
{
    /// <summary>The result of an account operation: the new tokens on success, or the reason it failed.</summary>
    public sealed record AuthOutcome(AuthStatus Status, TokenResponse? Tokens, string? Error)
    {
        public static AuthOutcome Succeeded(TokenResponse? tokens)
        {
            return new AuthOutcome(AuthStatus.Success, tokens, null);
        }

        public static AuthOutcome Invalid(string error)
        {
            return new AuthOutcome(AuthStatus.InvalidInput, null, error);
        }

        public static AuthOutcome Taken()
        {
            return new AuthOutcome(AuthStatus.LoginTaken, null, "Login is already taken");
        }

        public static AuthOutcome Rejected()
        {
            return new AuthOutcome(AuthStatus.InvalidCredentials, null, null);
        }
    }
}
