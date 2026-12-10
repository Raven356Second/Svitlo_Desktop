using Svitlo_Desktop.Services.Interfaces;

namespace Svitlo_Desktop.Tests.TestDoubles
{
    internal sealed class InMemoryTokenStore : ITokenStore
    {
        public InMemoryTokenStore(string? refreshToken = null)
        {
            RefreshToken = refreshToken;
        }

        public string? RefreshToken { get; private set; }

        public string? Read()
        {
            return RefreshToken;
        }

        public void Write(string refreshToken)
        {
            RefreshToken = refreshToken;
        }

        public void Delete()
        {
            RefreshToken = null;
        }
    }
}
