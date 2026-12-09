namespace Svitlo_Contracts.Auth
{
    /// <summary>Changes the signed-in account's password and ends its other sessions (FR-27).</summary>
    public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
}
