using System.Security.Claims;
using Svitlo_Api.Dto;
using Svitlo_Api.Helpers;
using Svitlo_Api.Infrastructure;
using Svitlo_Api.Services;
using Svitlo_Contracts.Auth;

namespace Svitlo_Api.Endpoints
{
    /// <summary>Registration, sign-in, refresh, sign-out and password change (FR-22–FR-24, FR-27).</summary>
    public static class AuthEndpoints
    {
        public const string InvalidCredentials = "Login or password is incorrect";

        public const string SessionExpired = "Session expired – sign in again";

        public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
        {
            RouteGroupBuilder group = app.MapGroup("/api/v1/auth");
            group.MapPost("/register", RegisterAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Register);
            group.MapPost("/sign-in", SignInAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.SignIn);
            group.MapPost("/refresh", RefreshAsync).AllowAnonymous();
            group.MapPost("/sign-out", SignOutAsync).AllowAnonymous();
            group.MapPost("/change-password", ChangePasswordAsync).RequireAuthorization().RequireRateLimiting(RateLimitPolicies.ChangePassword);
            return app;
        }

        private static async Task<IResult> RegisterAsync(RegisterRequest request, AccountService accounts, CancellationToken cancellationToken)
        {
            return ToResult(await accounts.RegisterAsync(request, cancellationToken), InvalidCredentials);
        }

        private static async Task<IResult> SignInAsync(SignInRequest request, AccountService accounts, CancellationToken cancellationToken)
        {
            return ToResult(await accounts.SignInAsync(request, cancellationToken), InvalidCredentials);
        }

        private static async Task<IResult> RefreshAsync(RefreshRequest request, AccountService accounts, CancellationToken cancellationToken)
        {
            return ToResult(await accounts.RefreshAsync(request, cancellationToken), SessionExpired);
        }

        private static async Task<IResult> SignOutAsync(SignOutRequest request, AccountService accounts, CancellationToken cancellationToken)
        {
            await accounts.SignOutAsync(request, cancellationToken);
            return Results.NoContent();
        }

        private static async Task<IResult> ChangePasswordAsync(
            ChangePasswordRequest request,
            ClaimsPrincipal user,
            AccountService accounts,
            CancellationToken cancellationToken)
        {
            AuthOutcome outcome = await accounts.ChangePasswordAsync(user.GetAccountId(), user.GetSessionId(), request, cancellationToken);
            return ToResult(outcome, SessionExpired);
        }

        private static IResult ToResult(AuthOutcome outcome, string rejectedMessage)
        {
            switch (outcome.Status)
            {
                case AuthStatus.Success:
                    return outcome.Tokens != null ? Results.Ok(outcome.Tokens) : Results.NoContent();
                case AuthStatus.InvalidInput:
                    return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: outcome.Error);
                case AuthStatus.LoginTaken:
                    return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: outcome.Error);
                default:
                    return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: rejectedMessage);
            }
        }
    }
}
