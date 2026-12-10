using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Svitlo_Api.Data;
using Svitlo_Api.Tests.TestInfrastructure;
using Svitlo_Contracts.Auth;

namespace Svitlo_Api.Tests.Endpoints
{
    public class AuthEndpointTests
    {
        private const string IncorrectCredentials = "Login or password is incorrect";

        [Fact(DisplayName = "Registers an account with a random GUID and a PBKDF2 hash, never the plain password, and signs it in")]
        public async Task Register_NewLogin_StoresHashAndReturnsTokens()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                TokenResponse tokens = await factory.CreateClient().RegisterAsync(ApiTestClient.NewLogin());

                Account account = await factory.QueryDatabaseAsync(db => db.Accounts.SingleAsync());
                Assert.NotEqual(Guid.Empty, account.Id);
                Assert.Equal(account.Id.ToString(), new JsonWebToken(tokens.AccessToken).Subject);
                Assert.NotEqual(ApiTestClient.Password, account.PasswordHash);
                Assert.StartsWith("AQAAAA", account.PasswordHash);
                string storedTokenHash = await factory.QueryDatabaseAsync(db => db.RefreshTokens.Select(token => token.TokenHash).SingleAsync());
                Assert.NotEqual(tokens.RefreshToken, storedTokenHash);
            }
        }

        [Fact(DisplayName = "Rejects a login that differs from an existing one only in letter case with 409")]
        public async Task Register_ExistingLoginOtherCase_Returns409()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = factory.CreateClient();
                await client.RegisterAsync("Alice.Smith");

                HttpResponseMessage response = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest("alice.smith", ApiTestClient.Password));

                Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
                Assert.Equal("Login is already taken", (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Title);
                Assert.Equal(1, await factory.QueryDatabaseAsync(db => db.Accounts.CountAsync()));
            }
        }

        [Theory(DisplayName = "Rejects logins and passwords that break the rules with 400 and the rule text")]
        [InlineData("ab", "long enough password", "3–32 characters")]
        [InlineData("has space", "long enough password", "3–32 characters")]
        [InlineData("valid_login", "short", "8–128 characters")]
        public async Task Register_BrokenRule_Returns400(string login, string password, string expectedText)
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpResponseMessage response = await factory.CreateClient().PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(login, password));

                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                Assert.Contains(expectedText, (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Title);
                Assert.Equal(0, await factory.QueryDatabaseAsync(db => db.Accounts.CountAsync()));
            }
        }

        [Fact(DisplayName = "Gives the same 401 message for a wrong password and for an unknown login")]
        public async Task SignIn_WrongPasswordOrUnknownLogin_SameMessage()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = factory.CreateClient();
                string login = ApiTestClient.NewLogin();
                await client.RegisterAsync(login);

                HttpResponseMessage wrongPassword = await client.PostAsJsonAsync("/api/v1/auth/sign-in", new SignInRequest(login, "wrong password!"));
                HttpResponseMessage unknownLogin = await client.PostAsJsonAsync("/api/v1/auth/sign-in", new SignInRequest("nobody_here", ApiTestClient.Password));

                Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized, unknownLogin.StatusCode);
                Assert.Equal(IncorrectCredentials, (await wrongPassword.Content.ReadFromJsonAsync<ProblemDetails>())!.Title);
                Assert.Equal(IncorrectCredentials, (await unknownLogin.Content.ReadFromJsonAsync<ProblemDetails>())!.Title);
            }
        }

        [Fact(DisplayName = "Signs in with the correct password regardless of the login's letter case")]
        public async Task SignIn_CorrectPassword_ReturnsTokens()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = factory.CreateClient();
                await client.RegisterAsync("Bob_Builder");

                HttpResponseMessage response = await client.PostAsJsonAsync("/api/v1/auth/sign-in", new SignInRequest("BOB_builder", ApiTestClient.Password));

                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.False(string.IsNullOrEmpty((await response.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken));
            }
        }

        [Fact(DisplayName = "Locks the account after 5 failed sign-ins, so even the correct password gets the generic error")]
        public async Task SignIn_FiveFailures_LocksAccount()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = factory.CreateClient();
                string login = ApiTestClient.NewLogin();
                await client.RegisterAsync(login);
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    await client.PostAsJsonAsync("/api/v1/auth/sign-in", new SignInRequest(login, "wrong password!"));
                }

                HttpResponseMessage response = await client.PostAsJsonAsync("/api/v1/auth/sign-in", new SignInRequest(login, ApiTestClient.Password));

                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
                Assert.Equal(IncorrectCredentials, (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Title);
            }
        }

        [Fact(DisplayName = "Rotates the refresh token within the session, and refuses an immediate retry with the used token without signing out")]
        public async Task Refresh_RotatesAndRefusesImmediateRetry()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = factory.CreateClient();
                TokenResponse first = await client.RegisterAsync(ApiTestClient.NewLogin());

                HttpResponseMessage rotated = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(first.RefreshToken));
                TokenResponse second = (await rotated.Content.ReadFromJsonAsync<TokenResponse>())!;
                HttpResponseMessage retried = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(first.RefreshToken));
                HttpResponseMessage withSecond = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(second.RefreshToken));

                Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
                Assert.NotEqual(first.RefreshToken, second.RefreshToken);
                Assert.Equal(SessionOf(first.AccessToken), SessionOf(second.AccessToken));
                Assert.Equal(HttpStatusCode.Unauthorized, retried.StatusCode);
                Assert.Equal(HttpStatusCode.OK, withSecond.StatusCode);
            }
        }

        [Fact(DisplayName = "Rejects an unknown refresh token with 401")]
        public async Task Refresh_UnknownToken_Returns401()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpResponseMessage response = await factory.CreateClient().PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest("not-a-real-token"));

                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            }
        }

        [Fact(DisplayName = "Revokes the session on sign-out, so its refresh token no longer works")]
        public async Task SignOut_RevokesSession()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = factory.CreateClient();
                TokenResponse tokens = await client.RegisterAsync(ApiTestClient.NewLogin());

                HttpResponseMessage signOut = await client.PostAsJsonAsync("/api/v1/auth/sign-out", new SignOutRequest(tokens.RefreshToken));
                HttpResponseMessage refresh = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(tokens.RefreshToken));

                Assert.Equal(HttpStatusCode.NoContent, signOut.StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
            }
        }

        [Fact(DisplayName = "Changes the password, keeps the account GUID and signs out only the other sessions")]
        public async Task ChangePassword_KeepsIdAndRevokesOtherSessions()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient anonymous = factory.CreateClient();
                string login = ApiTestClient.NewLogin();
                TokenResponse current = await anonymous.RegisterAsync(login);
                HttpResponseMessage otherSignIn = await anonymous.PostAsJsonAsync("/api/v1/auth/sign-in", new SignInRequest(login, ApiTestClient.Password));
                TokenResponse other = (await otherSignIn.Content.ReadFromJsonAsync<TokenResponse>())!;
                string idBefore = new JsonWebToken(current.AccessToken).Subject;

                HttpResponseMessage change = await factory.CreateClientWithToken(current.AccessToken)
                    .PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest(ApiTestClient.Password, "a brand new password"));

                Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
                HttpResponseMessage otherRefresh = await anonymous.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(other.RefreshToken));
                HttpResponseMessage currentRefresh = await anonymous.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(current.RefreshToken));
                HttpResponseMessage newSignIn = await anonymous.PostAsJsonAsync("/api/v1/auth/sign-in", new SignInRequest(login, "a brand new password"));
                Assert.Equal(HttpStatusCode.Unauthorized, otherRefresh.StatusCode);
                Assert.Equal(HttpStatusCode.OK, currentRefresh.StatusCode);
                Assert.Equal(HttpStatusCode.OK, newSignIn.StatusCode);
                Assert.Equal(idBefore, new JsonWebToken((await newSignIn.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken).Subject);
            }
        }

        [Fact(DisplayName = "Refuses a password change with a wrong current password and keeps the old password")]
        public async Task ChangePassword_WrongCurrent_Returns400()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient anonymous = factory.CreateClient();
                string login = ApiTestClient.NewLogin();
                TokenResponse tokens = await anonymous.RegisterAsync(login);

                HttpResponseMessage change = await factory.CreateClientWithToken(tokens.AccessToken)
                    .PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest("not my password", "a brand new password"));

                Assert.Equal(HttpStatusCode.BadRequest, change.StatusCode);
                HttpResponseMessage oldSignIn = await anonymous.PostAsJsonAsync("/api/v1/auth/sign-in", new SignInRequest(login, ApiTestClient.Password));
                Assert.Equal(HttpStatusCode.OK, oldSignIn.StatusCode);
            }
        }

        [Fact(DisplayName = "Rejects data requests without a token, with an expired token or with a tampered token")]
        public async Task DataEndpoint_InvalidTokens_Return401()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                TokenResponse tokens = await factory.CreateClient().RegisterAsync(ApiTestClient.NewLogin());
                string tampered = Tamper(tokens.AccessToken);
                string expired = CreateExpiredToken(new JsonWebToken(tokens.AccessToken));

                HttpResponseMessage none = await factory.CreateClient().GetAsync("/api/v1/settings/queue");
                HttpResponseMessage withTampered = await factory.CreateClientWithToken(tampered).GetAsync("/api/v1/settings/queue");
                HttpResponseMessage withExpired = await factory.CreateClientWithToken(expired).GetAsync("/api/v1/settings/queue");
                HttpResponseMessage withValid = await factory.CreateClientWithToken(tokens.AccessToken).GetAsync("/api/v1/settings/queue");

                Assert.Equal(HttpStatusCode.Unauthorized, none.StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized, withTampered.StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized, withExpired.StatusCode);
                Assert.Equal(HttpStatusCode.OK, withValid.StatusCode);
            }
        }

        private static string SessionOf(string accessToken)
        {
            return new JsonWebToken(accessToken).GetClaim("sid").Value;
        }

        /// <summary>Changes one character in the middle of the signature.</summary>
        private static string Tamper(string token)
        {
            int index = token.LastIndexOf('.') + 5;
            char replacement = token[index] == 'A' ? 'B' : 'A';
            return token.Substring(0, index) + replacement + token.Substring(index + 1);
        }

        private static string CreateExpiredToken(JsonWebToken valid)
        {
            DateTime issued = DateTime.UtcNow.AddHours(-2);
            SecurityTokenDescriptor descriptor = new SecurityTokenDescriptor
            {
                Issuer = valid.Issuer,
                Audience = valid.Audiences.Single(),
                IssuedAt = issued,
                NotBefore = issued,
                Expires = issued.AddMinutes(15),
                Claims = new Dictionary<string, object> { { "sub", valid.Subject }, { "sid", valid.GetClaim("sid").Value } },
                SigningCredentials = new SigningCredentials(
                    new SymmetricSecurityKey(Convert.FromBase64String(SvitloApiFactory.SigningKey)),
                    SecurityAlgorithms.HmacSha256),
            };
            return new JsonWebTokenHandler().CreateToken(descriptor);
        }
    }
}
