using System.Security.Claims;
using Svitlo_Api.Dto;
using Svitlo_Api.Helpers;
using Svitlo_Api.Infrastructure;
using Svitlo_Api.Services;
using Svitlo_Contracts.Schedules;
using Svitlo_Core.Exceptions;
using Svitlo_Core.Helpers;

namespace Svitlo_Api.Endpoints
{
    /// <summary>Schedule submission and the history reads (FR-9, FR-11, FR-13, FR-14).</summary>
    public static class ScheduleEndpoints
    {
        public static IEndpointRouteBuilder MapScheduleEndpoints(this IEndpointRouteBuilder app)
        {
            RouteGroupBuilder group = app.MapGroup("/api/v1").RequireAuthorization();
            group.MapPost("/schedules", SubmitAsync).RequireRateLimiting(RateLimitPolicies.Submit);
            group.MapGet("/queues/{queue}/dates", GetDatesAsync);
            group.MapGet("/queues/{queue}/dates/{date}/versions", GetVersionsAsync);
            group.MapGet("/queues/{queue}/dates/{date}/versions/{version:int}", GetVersionAsync);
            return app;
        }

        private static async Task<IResult> SubmitAsync(
            SubmitScheduleRequest request,
            ClaimsPrincipal user,
            ScheduleSubmissionService submissions,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(request.ScheduleJson))
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The schedule JSON is missing.");
            }

            if (request.ScheduleJson.Length > RequestLimitsOptions.MaxBodyBytes)
            {
                return Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "The schedule is larger than 1 MB.");
            }

            if (request.FetchedAtUtc == default)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The fetch time is missing.");
            }

            try
            {
                SubmitScheduleResponse response = await submissions.SubmitAsync(
                    request.ScheduleJson,
                    request.FetchedAtUtc,
                    user.GetAccountId(),
                    cancellationToken);
                return Results.Ok(response);
            }
            catch (ScheduleFormatException exception)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: exception.Message);
            }
        }

        private static async Task<IResult> GetDatesAsync(string queue, ScheduleQueryService queries, CancellationToken cancellationToken)
        {
            if (!QueuesHelper.IsValid(queue))
            {
                return UnknownQueue();
            }

            return Results.Ok(await queries.GetDatesAsync(queue, cancellationToken));
        }

        private static async Task<IResult> GetVersionsAsync(
            string queue,
            DateOnly date,
            ScheduleQueryService queries,
            CancellationToken cancellationToken)
        {
            if (!QueuesHelper.IsValid(queue))
            {
                return UnknownQueue();
            }

            return Results.Ok(await queries.GetVersionsAsync(queue, date, cancellationToken));
        }

        private static async Task<IResult> GetVersionAsync(
            string queue,
            DateOnly date,
            int version,
            ScheduleQueryService queries,
            CancellationToken cancellationToken)
        {
            if (!QueuesHelper.IsValid(queue))
            {
                return UnknownQueue();
            }

            VersionDto? found = await queries.GetVersionAsync(queue, date, version, cancellationToken);
            if (found == null)
            {
                return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "No such version.");
            }

            return Results.Ok(found);
        }

        private static IResult UnknownQueue()
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Unknown queue.");
        }
    }
}
