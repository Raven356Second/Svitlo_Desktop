using System.Security.Claims;
using Svitlo_Api.Dto;
using Svitlo_Api.Exceptions;
using Svitlo_Api.Helpers;
using Svitlo_Api.Infrastructure;
using Svitlo_Api.Services;
using Svitlo_Contracts.Ask;
using Svitlo_Core.Helpers;

namespace Svitlo_Api.Endpoints
{
    /// <summary>Ask: a question about the stored schedule, answered by Claude as server-sent events (FR-31, FR-32).</summary>
    public static class AskEndpoints
    {
        public const string NotUnderstoodTitle = "Claude did not understand the question.";

        public const string DailyLimitTitle = "You have asked as many questions as allowed today. Try again tomorrow.";

        public const string ServerBusyTitle = "Ask is busy right now. Try again in a minute.";

        public const string ServerDailyLimitTitle = "Ask has answered as many questions as allowed today. Try again tomorrow.";

        public static IEndpointRouteBuilder MapAskEndpoints(this IEndpointRouteBuilder app)
        {
            app.MapGroup("/api/v1").RequireAuthorization()
                .MapPost("/ask", AskAsync)
                .RequireRateLimiting(RateLimitPolicies.Ask);
            return app;
        }

        private static async Task<IResult> AskAsync(
            AskRequest request,
            ClaimsPrincipal user,
            AskService ask,
            AskQuota quota,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.Question) || request.Question.Length > AskRequest.MaxQuestionLength)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "The question must be 1 to " + AskRequest.MaxQuestionLength + " characters.");
            }

            if (!QueuesHelper.IsValid(request.Queue))
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Unknown queue.");
            }

            if (!ask.IsAvailable)
            {
                return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: AskEventNames.NotAvailableTitle);
            }

            Guid accountId = user.GetAccountId();
            AskQuotaResult quotaResult = quota.TryAcquire(accountId);
            if (quotaResult != AskQuotaResult.Allowed)
            {
                string title = quotaResult switch
                {
                    AskQuotaResult.DailyLimitReached => DailyLimitTitle,
                    AskQuotaResult.ServerDailyLimitReached => ServerDailyLimitTitle,
                    _ => ServerBusyTitle,
                };
                return Results.Problem(statusCode: StatusCodes.Status429TooManyRequests, title: title);
            }

            AskRequest trimmed = request with { Question = request.Question.Trim() };
            AskPlan? plan;
            try
            {
                plan = await ask.PlanAsync(trimmed, accountId, cancellationToken);
            }
            catch (AskModelException exception)
            {
                return Results.Problem(statusCode: StatusCodes.Status502BadGateway, title: exception.Message);
            }

            if (plan == null)
            {
                return Results.Problem(statusCode: StatusCodes.Status502BadGateway, title: NotUnderstoodTitle);
            }

            return TypedResults.ServerSentEvents(ask.StreamAsync(trimmed.Question, plan, accountId, cancellationToken));
        }
    }
}
