using System.Net;
using System.Net.Http.Json;
using Svitlo_Api.Tests.TestInfrastructure;
using Svitlo_Contracts.Auth;
using Svitlo_Contracts.Health;

namespace Svitlo_Api.Tests.Endpoints
{
    public class HealthAndTransportTests
    {
        [Fact(DisplayName = "Reports healthy when the database is reachable and its schema is current")]
        public async Task Health_DatabaseReady_Returns200()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpResponseMessage response = await factory.CreateClient().GetAsync("/health");

                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                HealthResponse? health = await response.Content.ReadFromJsonAsync<HealthResponse>();
                Assert.Equal("Healthy", health!.Status);
            }
        }

        [Fact(DisplayName = "Answers health and data requests with 503 'Database schema mismatch' when migrations are missing")]
        public async Task SchemaMismatch_Returns503Everywhere()
        {
            using (SvitloApiFactory factory = SvitloApiFactory.WithRealSchemaCheck())
            {
                HttpClient client = factory.CreateClient();

                HttpResponseMessage health = await client.GetAsync("/health");
                HttpResponseMessage register = await client.PostAsJsonAsync(
                    "/api/v1/auth/register",
                    new RegisterRequest(ApiTestClient.NewLogin(), ApiTestClient.Password));

                Assert.Equal(HttpStatusCode.ServiceUnavailable, health.StatusCode);
                Assert.Equal("Database schema mismatch", (await health.Content.ReadFromJsonAsync<HealthResponse>())!.Reason);
                Assert.Equal(HttpStatusCode.ServiceUnavailable, register.StatusCode);
                Assert.Contains("Database schema mismatch", await register.Content.ReadAsStringAsync());
            }
        }

        [Fact(DisplayName = "Rejects plain-HTTP requests instead of answering or redirecting them")]
        public async Task PlainHttp_IsRejectedWithoutTokens()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                string login = ApiTestClient.NewLogin();
                await factory.CreateClient().RegisterAsync(login);
                HttpClient http = factory.CreateClient();
                http.BaseAddress = new Uri("http://localhost/");

                HttpResponseMessage health = await http.GetAsync("/health");
                HttpResponseMessage signIn = await http.PostAsJsonAsync("/api/v1/auth/sign-in", new SignInRequest(login, ApiTestClient.Password));

                Assert.Equal(HttpStatusCode.BadRequest, health.StatusCode);
                Assert.Equal(HttpStatusCode.BadRequest, signIn.StatusCode);
                Assert.DoesNotContain("accessToken", await signIn.Content.ReadAsStringAsync());
            }
        }
    }
}
