using System.Net.Http;

namespace Svitlo_Desktop.Tests.TestDoubles
{
    /// <summary>Creates clients over one fake handler, without disposing it between calls.</summary>
    internal sealed class FakeHttpClientFactory : IHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;

        public FakeHttpClientFactory(HttpMessageHandler handler)
        {
            _handler = handler;
        }

        public HttpClient CreateClient(string name)
        {
            return new HttpClient(_handler, false);
        }
    }
}
