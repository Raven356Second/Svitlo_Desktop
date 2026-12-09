using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Svitlo_Contracts.Auth;
using Svitlo_Contracts.Schedules;

namespace Svitlo_Api.Tests.TestInfrastructure
{
    /// <summary>Shortcuts for calling the API in tests.</summary>
    public static class ApiTestClient
    {
        public const string Password = "correct horse battery";

        /// <summary>Returns a login that no other test uses.</summary>
        public static string NewLogin()
        {
            return "user_" + Guid.NewGuid().ToString("N").Substring(0, 12);
        }

        /// <summary>Registers an account and returns its tokens; fails the test if registration fails.</summary>
        public static async Task<TokenResponse> RegisterAsync(this HttpClient client, string login, string password = Password)
        {
            HttpResponseMessage response = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(login, password));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<TokenResponse>())!;
        }

        /// <summary>Returns a client that sends the access token.</summary>
        public static HttpClient CreateClientWithToken(this SvitloApiFactory factory, string accessToken)
        {
            HttpClient client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            return client;
        }

        /// <summary>Registers a new account and returns a client that sends its access token.</summary>
        public static async Task<HttpClient> CreateSignedInClientAsync(this SvitloApiFactory factory)
        {
            TokenResponse tokens = await factory.CreateClient().RegisterAsync(NewLogin());
            return factory.CreateClientWithToken(tokens.AccessToken);
        }

        public static Task<HttpResponseMessage> PostScheduleAsync(this HttpClient client, string json)
        {
            return client.PostAsJsonAsync("/api/v1/schedules", new SubmitScheduleRequest(json, DateTimeOffset.UtcNow));
        }

        /// <summary>Submits a schedule and returns the results; fails the test unless the API answers 200.</summary>
        public static async Task<SubmitScheduleResponse> SubmitAsync(this HttpClient client, string json)
        {
            HttpResponseMessage response = await client.PostScheduleAsync(json);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<SubmitScheduleResponse>())!;
        }
    }
}
