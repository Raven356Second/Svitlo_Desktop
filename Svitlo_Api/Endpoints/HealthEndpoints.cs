using Svitlo_Api.Services;
using Svitlo_Contracts.Health;

namespace Svitlo_Api.Endpoints
{
    /// <summary><c>GET /health</c> (FR-17): 200 when the database is reachable and its schema current, otherwise 503.</summary>
    public static class HealthEndpoints
    {
        public const string Healthy = "Healthy";

        public const string Unhealthy = "Unhealthy";

        public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
        {
            app.MapGet("/health", GetHealthAsync).AllowAnonymous();
            return app;
        }

        private static async Task<IResult> GetHealthAsync(DatabaseStatus status, CancellationToken cancellationToken)
        {
            string? problem = await status.GetHealthProblemAsync(cancellationToken);
            if (problem == null)
            {
                return Results.Ok(new HealthResponse(Healthy, null));
            }

            return Results.Json(new HealthResponse(Unhealthy, problem), statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
}
