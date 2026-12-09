using System.Net;
using System.Net.Http.Json;
using Svitlo_Api.Tests.TestInfrastructure;
using Svitlo_Contracts.Auth;

namespace Svitlo_Api.Tests.Endpoints
{
    public class RateLimitTests
    {
        [Fact(DisplayName = "Answers the sixth registration from one address within an hour with 429")]
        public async Task Register_SixthInHour_Returns429()
        {
            Dictionary<string, string?> settings = new Dictionary<string, string?> { { "RateLimits:RegisterPerHour", "5" } };
            using (SvitloApiFactory factory = SvitloApiFactory.WithSettings(settings))
            {
                HttpClient client = factory.CreateClient();
                for (int count = 0; count < 5; count++)
                {
                    await client.RegisterAsync(ApiTestClient.NewLogin());
                }

                HttpResponseMessage sixth = await client.PostAsJsonAsync(
                    "/api/v1/auth/register",
                    new RegisterRequest(ApiTestClient.NewLogin(), ApiTestClient.Password));

                Assert.Equal(HttpStatusCode.TooManyRequests, sixth.StatusCode);
            }
        }

        [Fact(DisplayName = "Answers the eleventh sign-in from one address within a minute with 429")]
        public async Task SignIn_EleventhInMinute_Returns429()
        {
            Dictionary<string, string?> settings = new Dictionary<string, string?> { { "RateLimits:SignInPerMinute", "10" } };
            using (SvitloApiFactory factory = SvitloApiFactory.WithSettings(settings))
            {
                HttpClient client = factory.CreateClient();
                SignInRequest request = new SignInRequest("nobody_here", ApiTestClient.Password);
                for (int count = 0; count < 10; count++)
                {
                    Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/sign-in", request)).StatusCode);
                }

                HttpResponseMessage eleventh = await client.PostAsJsonAsync("/api/v1/auth/sign-in", request);

                Assert.Equal(HttpStatusCode.TooManyRequests, eleventh.StatusCode);
            }
        }

        [Fact(DisplayName = "Answers an account's eleventh password change within a minute with 429, separately from the sign-in limit")]
        public async Task ChangePassword_EleventhInMinute_Returns429()
        {
            Dictionary<string, string?> settings = new Dictionary<string, string?> { { "RateLimits:SignInPerMinute", "10" } };
            using (SvitloApiFactory factory = SvitloApiFactory.WithSettings(settings))
            {
                HttpClient anonymous = factory.CreateClient();
                string login = ApiTestClient.NewLogin();
                TokenResponse tokens = await anonymous.RegisterAsync(login);
                HttpClient client = factory.CreateClientWithToken(tokens.AccessToken);
                ChangePasswordRequest request = new ChangePasswordRequest(ApiTestClient.Password, "short");
                for (int count = 0; count < 10; count++)
                {
                    Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/change-password", request)).StatusCode);
                }

                HttpResponseMessage eleventh = await client.PostAsJsonAsync("/api/v1/auth/change-password", request);
                HttpResponseMessage signIn = await anonymous.PostAsJsonAsync("/api/v1/auth/sign-in", new SignInRequest(login, ApiTestClient.Password));

                Assert.Equal(HttpStatusCode.TooManyRequests, eleventh.StatusCode);
                Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
            }
        }

        [Fact(DisplayName = "Answers an account's seventh submission within a minute with 429, without limiting other accounts")]
        public async Task Submit_SeventhInMinute_Returns429()
        {
            Dictionary<string, string?> settings = new Dictionary<string, string?> { { "RateLimits:SubmitPerMinute", "6" } };
            using (SvitloApiFactory factory = SvitloApiFactory.WithSettings(settings))
            {
                HttpClient first = await factory.CreateSignedInClientAsync();
                HttpClient second = await factory.CreateSignedInClientAsync();
                string json = FixtureJson.Load();
                for (int count = 0; count < 6; count++)
                {
                    await first.SubmitAsync(json);
                }

                HttpResponseMessage seventh = await first.PostScheduleAsync(json);
                HttpResponseMessage otherAccount = await second.PostScheduleAsync(json);

                Assert.Equal(HttpStatusCode.TooManyRequests, seventh.StatusCode);
                Assert.Equal(HttpStatusCode.OK, otherAccount.StatusCode);
            }
        }
    }
}
