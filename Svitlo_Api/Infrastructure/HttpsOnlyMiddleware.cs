namespace Svitlo_Api.Infrastructure
{
    /// <summary>
    /// Rejects plain-HTTP requests with 400 instead of redirecting them, so no data or token is ever returned over HTTP
    /// (FR-21, FR-29).
    /// </summary>
    public sealed class HttpsOnlyMiddleware
    {
        private readonly RequestDelegate _next;

        public HttpsOnlyMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            if (!context.Request.IsHttps)
            {
                await Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "HTTPS is required.").ExecuteAsync(context);
                return;
            }

            await _next(context);
        }
    }
}
