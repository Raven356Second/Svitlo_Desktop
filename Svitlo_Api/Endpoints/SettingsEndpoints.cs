using System.Security.Claims;
using Svitlo_Api.Helpers;
using Svitlo_Api.Services;
using Svitlo_Contracts.Settings;
using Svitlo_Core.Helpers;

namespace Svitlo_Api.Endpoints
{
    /// <summary>The account's selected queue (FR-10). The account always comes from the access token.</summary>
    public static class SettingsEndpoints
    {
        public static IEndpointRouteBuilder MapSettingsEndpoints(this IEndpointRouteBuilder app)
        {
            RouteGroupBuilder group = app.MapGroup("/api/v1/settings").RequireAuthorization();
            group.MapGet("/queue", GetQueueAsync);
            group.MapPut("/queue", PutQueueAsync);
            return app;
        }

        private static async Task<IResult> GetQueueAsync(ClaimsPrincipal user, UserSettingsService settings, CancellationToken cancellationToken)
        {
            return Results.Ok(new QueueSettingDto(await settings.GetQueueAsync(user.GetAccountId(), cancellationToken)));
        }

        private static async Task<IResult> PutQueueAsync(
            QueueSettingDto request,
            ClaimsPrincipal user,
            UserSettingsService settings,
            CancellationToken cancellationToken)
        {
            if (request.Queue == null || !QueuesHelper.IsValid(request.Queue))
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Unknown queue.");
            }

            await settings.SetQueueAsync(user.GetAccountId(), request.Queue, cancellationToken);
            return Results.NoContent();
        }
    }
}
