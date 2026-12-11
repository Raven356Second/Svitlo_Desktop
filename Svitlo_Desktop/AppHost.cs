using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Svitlo_Desktop.Services;
using Svitlo_Desktop.Services.Interfaces;
using Svitlo_Desktop.ViewModels;

namespace Svitlo_Desktop
{
    /// <summary>
    /// Builds the desktop app's host: configuration from <c>appsettings.json</c> and <c>appsettings.{Environment}.json</c>,
    /// logging (NFR-4) and every service, view model and window (FR-1).
    /// </summary>
    public static class AppHost
    {
        public const string EventLogSource = "Svitlo_Desktop";

        private const long LogFileSizeLimitBytes = 10L * 1024 * 1024;

        private const int RetainedLogFiles = 5;

        public static IHost Build(string[] args, AppPaths paths)
        {
            HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
            {
                Args = args,
                ContentRootPath = AppContext.BaseDirectory,
            });

            bool eventLogMissing = ConfigureLogging(builder, paths);
            IServiceCollection services = builder.Services;
            services.AddSingleton(paths);
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton(provider => ApiSettings.FromConfiguration(
                builder.Configuration, provider.GetRequiredService<ILoggerFactory>().CreateLogger<ApiSettings>()));
            services.AddSingleton(provider => FetchSettings.FromConfiguration(
                builder.Configuration, provider.GetRequiredService<ILoggerFactory>().CreateLogger<FetchSettings>()));
            services.AddHttpClient(SvitloApiClient.HttpClientName);
            services.AddSingleton<ITokenStore, DpapiTokenStore>();
            services.AddSingleton<ILocalSettingsStore, JsonLocalSettingsStore>();
            services.AddSingleton<ISvitloApiClient, SvitloApiClient>();
            services.AddSingleton<BrowserPageHost>();
            services.AddSingleton<IScheduleSource, ScheduleFetcher>();
            services.AddSingleton<AuthViewModel>();
            services.AddSingleton<AskViewModel>();
            services.AddSingleton<MainViewModel>();
            services.AddSingleton<MainWindow>();

            IHost host = builder.Build();
            if (eventLogMissing)
            {
                host.Services.GetRequiredService<ILogger<App>>().LogWarning(
                    "Log:Sink is EventLog, but the event source {Source} is not registered; logging to the file instead.", EventLogSource);
            }

            return host;
        }

        /// <summary>
        /// Logs to the rolling file, or to the Event Log when <c>Log:Sink</c> is <c>EventLog</c> and the source exists.
        /// Returns true when the Event Log was requested but its source is missing.
        /// </summary>
        private static bool ConfigureLogging(HostApplicationBuilder builder, AppPaths paths)
        {
            builder.Logging.ClearProviders();
            bool wantsEventLog = string.Equals(builder.Configuration["Log:Sink"], "EventLog", StringComparison.OrdinalIgnoreCase);
            if (wantsEventLog && EventSourceExists())
            {
                builder.Logging.AddEventLog(settings => settings.SourceName = EventLogSource);
                return false;
            }

            // The HTTP client logs every request at Information. Only warnings are kept from it and from the framework,
            // in the Serilog sink as well as in the "Logging" filters.
            Serilog.Core.Logger fileLogger = new LoggerConfiguration()
                .MinimumLevel.Information()
                .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
                .MinimumLevel.Override("System.Net.Http", Serilog.Events.LogEventLevel.Warning)
                .WriteTo.File(
                    Path.Combine(paths.LogsFolder, "svitlo-.log"),
                    rollingInterval: RollingInterval.Day,
                    fileSizeLimitBytes: LogFileSizeLimitBytes,
                    rollOnFileSizeLimit: true,
                    retainedFileCountLimit: RetainedLogFiles)
                .CreateLogger();
            builder.Logging.AddSerilog(fileLogger, true);
            return wantsEventLog;
        }

        private static bool EventSourceExists()
        {
            try
            {
                return EventLog.SourceExists(EventLogSource);
            }
            catch (Exception ex) when (ex is SecurityException || ex is InvalidOperationException)
            {
                return false;
            }
        }
    }
}
