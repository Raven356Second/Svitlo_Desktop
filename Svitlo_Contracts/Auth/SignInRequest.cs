namespace Svitlo_Contracts.Auth
{
    /// <summary>Signs in with a login and password (FR-23).</summary>
    public sealed record SignInRequest(string Login, string Password);
}
