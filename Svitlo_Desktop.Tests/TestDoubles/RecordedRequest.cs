using System.Net.Http;

namespace Svitlo_Desktop.Tests.TestDoubles
{
    /// <summary>A request seen by <see cref="FakeHttpHandler"/>: method, path, bearer token and body.</summary>
    internal sealed record RecordedRequest(HttpMethod Method, string Path, string? BearerToken, string? Body);
}
