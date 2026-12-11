using System.Net;

namespace Svitlo_Desktop.Tests.TestDoubles
{
    /// <summary>API response bodies shared by the API client tests.</summary>
    internal static class ApiResponses
    {
        /// <summary>A token response with the given access and refresh tokens.</summary>
        public static string Tokens(string access, string refresh)
        {
            return "{\"accessToken\":\"" + access + "\",\"accessTokenExpiresAtUtc\":\"2026-12-03T10:15:00Z\"," +
                "\"refreshToken\":\"" + refresh + "\",\"refreshTokenExpiresAtUtc\":\"2027-01-02T10:00:00Z\"}";
        }

        /// <summary>A problem-details response with the given status and title.</summary>
        public static HttpResponseMessage Problem(HttpStatusCode status, string title)
        {
            return FakeHttpHandler.Json(status, "{\"title\":\"" + title + "\",\"status\":" + (int)status + "}");
        }
    }
}
