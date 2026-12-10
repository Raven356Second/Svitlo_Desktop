using System.Data.Common;
using Microsoft.AspNetCore.Diagnostics;
using Svitlo_Api.Services;

namespace Svitlo_Api.Infrastructure
{
    /// <summary>
    /// Turns database connection failures into 503 "Database unavailable", so the desktop app switches to limited mode
    /// instead of showing a generic error (FR-17).
    /// </summary>
    public sealed class DatabaseExceptionHandler : IExceptionHandler
    {
        private readonly ILogger<DatabaseExceptionHandler> _logger;

        public DatabaseExceptionHandler(ILogger<DatabaseExceptionHandler> logger)
        {
            _logger = logger;
        }

        public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            if (!IsDatabaseFailure(exception))
            {
                return false;
            }

            _logger.LogError(exception, "A database call failed.");
            await Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: DatabaseStatus.Unavailable).ExecuteAsync(httpContext);
            return true;
        }

        private static bool IsDatabaseFailure(Exception exception)
        {
            for (Exception? current = exception; current != null; current = current.InnerException)
            {
                if (current is DbException)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
