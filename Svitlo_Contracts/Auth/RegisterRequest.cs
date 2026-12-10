namespace Svitlo_Contracts.Auth
{
    /// <summary>Creates an account and signs it in (FR-22).</summary>
    /// <param name="Login">3–32 characters from A–Z, a–z, 0–9, '.', '_' and '-'; unique regardless of letter case.</param>
    /// <param name="Password">8–128 characters.</param>
    public sealed record RegisterRequest(string Login, string Password);
}
