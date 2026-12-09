namespace Svitlo_Api.Services
{
    /// <summary>Token settings from the <c>Jwt</c> section (Q26). The signing key is read separately, see <see cref="JwtSigningKey"/>.</summary>
    public sealed class JwtOptions
    {
        public string Issuer { get; set; } = "Svitlo_Api";

        public string Audience { get; set; } = "Svitlo_Desktop";

        public int AccessTokenMinutes { get; set; } = 15;

        public int RefreshTokenDays { get; set; } = 30;
    }
}
