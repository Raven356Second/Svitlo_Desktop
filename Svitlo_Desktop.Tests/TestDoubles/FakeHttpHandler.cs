using System.Net;
using System.Net.Http;
using System.Text;

namespace Svitlo_Desktop.Tests.TestDoubles
{
    /// <summary>
    /// Answers HTTP requests from a function and records them, so the API client is tested without a network (FR-25).
    /// </summary>
    internal sealed class FakeHttpHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _respond;
        private readonly List<RecordedRequest> _requests = new List<RecordedRequest>();

        public FakeHttpHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond)
        {
            _respond = (request, cancellationToken) => respond(request);
        }

        /// <param name="respond">Receives the request's cancellation token, like a real handler.</param>
        public FakeHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
        {
            _respond = respond;
        }

        public IReadOnlyList<RecordedRequest> Requests
        {
            get
            {
                lock (_requests)
                {
                    return _requests.ToList();
                }
            }
        }

        public static HttpResponseMessage Json(HttpStatusCode status, string json)
        {
            return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string? body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            lock (_requests)
            {
                _requests.Add(new RecordedRequest(request.Method, request.RequestUri!.AbsolutePath, request.Headers.Authorization?.Parameter, body));
            }

            return await _respond(request, cancellationToken);
        }
    }
}
