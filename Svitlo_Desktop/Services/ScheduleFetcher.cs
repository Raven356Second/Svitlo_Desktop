using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Svitlo_Desktop.Dto;
using Svitlo_Desktop.Exceptions;
using Svitlo_Desktop.Services.Interfaces;

namespace Svitlo_Desktop.Services
{
    /// <summary>
    /// Loads the shutdowns page and reads <c>DisconSchedule.fact</c> every 2 s until it exists (FR-5, PT-2).
    /// When the page has loaded but holds no schedule, it reports a challenge, so the user can complete the check in the
    /// visible panel, and waits for the challenge timeout from that moment (FR-6, A8). It never changes the user agent,
    /// writes cookies or interacts with the page; the read script only reads the schedule object.
    /// </summary>
    public sealed class ScheduleFetcher : IScheduleSource
    {
        public static readonly Uri ShutdownsUrl = new Uri("https://www.dtek-krem.com.ua/ua/shutdowns");

        /// <summary>Returns the schedule object as JSON text, or null when the page does not define it.</summary>
        public const string ReadScript =
            "(() => {" +
            " const f = (typeof DisconSchedule !== 'undefined' && DisconSchedule) ? DisconSchedule.fact : null;" +
            " return (f && f.data) ? JSON.stringify(f) : null;" +
            "})()";

        /// <summary>Errors that come from the app replacing its own navigation, not from the site (PT-2).</summary>
        private static readonly string[] ReplacedNavigationErrors = { "OperationCanceled", "ConnectionAborted" };

        private readonly BrowserPageHost _host;
        private readonly FetchSettings _settings;
        private readonly TimeProvider _time;
        private readonly ILogger<ScheduleFetcher> _logger;

        public ScheduleFetcher(BrowserPageHost host, FetchSettings settings, TimeProvider time, ILogger<ScheduleFetcher> logger)
        {
            _host = host;
            _settings = settings;
            _time = time;
            _logger = logger;
        }

        public async Task<string> FetchAsync(IProgress<FetchProgress> progress, CancellationToken cancellationToken)
        {
            IBrowserPage page = _host.Page ?? throw new ScheduleFetchException("The browser is not ready yet.");
            await page.EnsureReadyAsync(cancellationToken);

            BrowserNavigation? lastNavigation = null;
            EventHandler<BrowserNavigation> onNavigation = (sender, navigation) => lastNavigation = navigation;
            page.NavigationCompleted += onNavigation;
            try
            {
                return await PollAsync(page, () => lastNavigation, progress, cancellationToken);
            }
            finally
            {
                page.NavigationCompleted -= onNavigation;
            }
        }

        private async Task<string> PollAsync(
            IBrowserPage page,
            Func<BrowserNavigation?> lastNavigation,
            IProgress<FetchProgress> progress,
            CancellationToken cancellationToken)
        {
            page.Navigate(ShutdownsUrl);
            TimeSpan timeout = _settings.PageLoadTimeout;
            DateTimeOffset deadline = _time.GetUtcNow().Add(timeout);
            bool challengeShown = false;
            while (true)
            {
                await Task.Delay(FetchSettings.PollInterval, _time, cancellationToken);
                string? json = await TryReadAsync(page);
                if (json != null)
                {
                    if (challengeShown)
                    {
                        _logger.LogInformation("The schedule became readable after the challenge.");
                        progress.Report(FetchProgress.ChallengeCleared);
                    }

                    return json;
                }

                BrowserNavigation? navigation = lastNavigation();
                if (!challengeShown && navigation != null)
                {
                    if (!navigation.IsSuccess && !ReplacedNavigationErrors.Contains(navigation.ErrorStatus))
                    {
                        throw new ScheduleFetchException("The page could not be loaded: " + Describe(navigation) + ".");
                    }

                    if (navigation.IsSuccess)
                    {
                        challengeShown = true;
                        timeout = _settings.ChallengeTimeout;
                        deadline = _time.GetUtcNow().Add(timeout);
                        _logger.LogInformation("The page loaded without the schedule; showing it for the user to complete the check.");
                        progress.Report(FetchProgress.ChallengeShown);
                        continue;
                    }
                }

                if (_time.GetUtcNow() >= deadline)
                {
                    throw ScheduleFetchException.TimedOut(timeout);
                }
            }
        }

        private async Task<string?> TryReadAsync(IBrowserPage page)
        {
            try
            {
                string raw = await page.ExecuteScriptAsync(ReadScript);
                return JsonSerializer.Deserialize<string?>(raw);
            }
            catch (Exception ex) when (ex is JsonException || ex is InvalidOperationException)
            {
                _logger.LogDebug(ex, "The schedule could not be read from the page yet.");
                return null;
            }
        }

        private static string Describe(BrowserNavigation navigation)
        {
            if (navigation.HttpStatusCode > 0)
            {
                return "HTTP " + navigation.HttpStatusCode.ToString(CultureInfo.InvariantCulture);
            }

            return navigation.ErrorStatus;
        }
    }
}
