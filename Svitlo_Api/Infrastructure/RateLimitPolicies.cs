using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Svitlo_Api.Dto;
using Svitlo_Api.Helpers;

namespace Svitlo_Api.Infrastructure
{
    /// <summary>The rate-limit policies (Q25, Q27). Rejected requests get 429.</summary>
    public static class RateLimitPolicies
    {
        public const string Submit = "submit";

        public const string SignIn = "sign-in";

        public const string Register = "register";

        public const string ChangePassword = "change-password";

        public const string Ask = "ask";

        /// <summary>The problem title of every rejected request, so clients can show why.</summary>
        public const string TooManyRequestsTitle = "Too many requests. Try again later.";

        public static IServiceCollection AddSvitloRateLimits(this IServiceCollection services)
        {
            services.AddOptions<RequestLimitsOptions>().BindConfiguration("RateLimits");
            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = (context, cancellationToken) => new ValueTask(
                    Results.Problem(statusCode: StatusCodes.Status429TooManyRequests, title: TooManyRequestsTitle).ExecuteAsync(context.HttpContext));
            });
            services.AddOptions<RateLimiterOptions>().Configure<IOptions<RequestLimitsOptions>>((options, limits) =>
            {
                RequestLimitsOptions values = limits.Value;
                options.AddPolicy(Submit, context => FixedWindow(AccountOrAddress(context), values.SubmitPerMinute, TimeSpan.FromMinutes(1)));
                options.AddPolicy(SignIn, context => FixedWindow(Address(context), values.SignInPerMinute, TimeSpan.FromMinutes(1)));
                options.AddPolicy(ChangePassword, context => FixedWindow(AccountOrAddress(context), values.SignInPerMinute, TimeSpan.FromMinutes(1)));
                options.AddPolicy(Ask, context => FixedWindow(AccountOrAddress(context), values.AskPerMinute, TimeSpan.FromMinutes(1)));
                options.AddPolicy(Register, context => FixedWindow(Address(context), values.RegisterPerHour, TimeSpan.FromHours(1)));
            });
            return services;
        }

        private static RateLimitPartition<string> FixedWindow(string key, int permits, TimeSpan window)
        {
            return RateLimitPartition.GetFixedWindowLimiter(
                key,
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = window, QueueLimit = 0 });
        }

        private static string AccountOrAddress(HttpContext context)
        {
            return context.User.FindFirstValue(AccountClaimsHelper.AccountId) ?? Address(context);
        }

        private static string Address(HttpContext context)
        {
            return context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        }
    }
}
