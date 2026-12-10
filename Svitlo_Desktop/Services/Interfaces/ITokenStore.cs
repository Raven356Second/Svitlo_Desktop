namespace Svitlo_Desktop.Services.Interfaces
{
    /// <summary>Stores the refresh token, and only the refresh token, between runs (FR-23).</summary>
    public interface ITokenStore
    {
        /// <summary>Returns the stored refresh token, or null when there is none or it cannot be decrypted.</summary>
        string? Read();

        void Write(string refreshToken);

        void Delete();
    }
}
