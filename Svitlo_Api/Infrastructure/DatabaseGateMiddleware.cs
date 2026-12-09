using Svitlo_Api.Services;

namespace Svitlo_Api.Infrastructure
{
    /// <summary>Answers every <c>/api</c> request with 503 while the database schema does not match (FR-2).</summary>
    public sealed class DatabaseGateMiddleware
    {
        private readonly RequestDelegate _next;

        public DatabaseGateMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(HttpContext context, DatabaseStatus status)
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                string? problem = await status.GetBlockingProblemAsync(context.RequestAborted);
                if (problem != null)
                {
                    await Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: problem).ExecuteAsync(context);
                    return;
                }
            }

            await _next(context);
        }
    }
}
