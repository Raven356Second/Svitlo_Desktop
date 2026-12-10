using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Svitlo_Desktop.Dto;
using Svitlo_Desktop.Exceptions;
using Svitlo_Desktop.Services;
using Svitlo_Desktop.Services.Interfaces;
using Svitlo_Desktop.Tests.TestDoubles;

namespace Svitlo_Desktop.Tests.Services
{
    public class ScheduleFetcherTests
    {
        private const string ScheduleText = "{\"data\":{},\"update\":\"03.12.2026 11:05\"}";

        private static readonly FetchSettings Settings = new FetchSettings(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(180));

        private static ScheduleFetcher CreateFetcher(IBrowserPage? page, FakeTimeProvider time)
        {
            BrowserPageHost host = new BrowserPageHost();
            if (page != null)
            {
                host.Attach(page);
            }

            return new ScheduleFetcher(host, Settings, time, NullLogger<ScheduleFetcher>.Instance);
        }

        /// <summary>
        /// Runs a fetch, advancing the fake clock by one poll interval whenever the fetcher waits, until it finishes.
        /// </summary>
        private static async Task<Task<string>> RunAsync(ScheduleFetcher fetcher, FakeBrowserPage page, FakeTimeProvider time, IProgress<FetchProgress> progress)
        {
            Task<string> fetch = fetcher.FetchAsync(progress, CancellationToken.None);
            for (int step = 0; step < 200 && !fetch.IsCompleted; step++)
            {
                int reads = page.Reads;
                time.Advance(FetchSettings.PollInterval);
                for (int wait = 0; wait < 200 && !fetch.IsCompleted && page.Reads == reads; wait++)
                {
                    await Task.Delay(5);
                }
            }

            await Task.WhenAny(fetch, Task.Delay(TimeSpan.FromSeconds(5)));
            Assert.True(fetch.IsCompleted, "The fetch did not finish.");
            return fetch;
        }

        [Fact(DisplayName = "Returns the schedule as soon as the page defines it, without showing the browser")]
        public async Task Fetch_ScheduleAvailable_ReturnsIt()
        {
            FakeTimeProvider time = new FakeTimeProvider();
            FakeBrowserPage page = new FakeBrowserPage(read => ScheduleText);
            RecordingProgress<FetchProgress> progress = new RecordingProgress<FetchProgress>();

            Task<string> fetch = await RunAsync(CreateFetcher(page, time), page, time, progress);

            Assert.Equal(ScheduleText, await fetch);
            Assert.Equal(1, page.Navigations);
            Assert.Empty(progress.Reports);
        }

        [Fact(DisplayName = "Stops with \"Timed out after 30 s\" when the page neither loads nor shows a schedule in time")]
        public async Task Fetch_NothingWithinPageLoadTimeout_TimesOut()
        {
            FakeTimeProvider time = new FakeTimeProvider();
            FakeBrowserPage page = new FakeBrowserPage(read => null);

            Task<string> fetch = await RunAsync(CreateFetcher(page, time), page, time, new RecordingProgress<FetchProgress>());

            ScheduleFetchException exception = await Assert.ThrowsAsync<ScheduleFetchException>(() => fetch);
            Assert.True(exception.IsTimeout);
            Assert.Equal("Timed out after 30 s", exception.Message);
        }

        [Fact(DisplayName = "Shows the page as a challenge when it loads without a schedule, and hides it once the schedule appears")]
        public async Task Fetch_ChallengeCompleted_ReportsShownThenCleared()
        {
            FakeTimeProvider time = new FakeTimeProvider();
            FakeBrowserPage page = new FakeBrowserPage(read => read >= 4 ? ScheduleText : null)
            {
                AfterRead = (browser, read) =>
                {
                    if (read == 1)
                    {
                        browser.CompleteNavigation(true);
                    }
                },
            };
            RecordingProgress<FetchProgress> progress = new RecordingProgress<FetchProgress>();

            Task<string> fetch = await RunAsync(CreateFetcher(page, time), page, time, progress);

            Assert.Equal(ScheduleText, await fetch);
            Assert.Equal(new[] { FetchProgress.ChallengeShown, FetchProgress.ChallengeCleared }, progress.Reports);
        }

        [Fact(DisplayName = "Gives the user the challenge timeout of 180 s, counted from when the page is shown")]
        public async Task Fetch_ChallengeNotCompleted_TimesOutAfterChallengeTimeout()
        {
            FakeTimeProvider time = new FakeTimeProvider();
            DateTimeOffset start = time.GetUtcNow();
            DateTimeOffset? shownAt = null;
            FakeBrowserPage page = new FakeBrowserPage(read => null)
            {
                AfterRead = (browser, read) =>
                {
                    if (read == 5)
                    {
                        browser.CompleteNavigation(true);
                    }
                },
            };
            CallbackProgress progress = new CallbackProgress(report =>
            {
                if (report == FetchProgress.ChallengeShown)
                {
                    shownAt = time.GetUtcNow();
                }
            });

            Task<string> fetch = await RunAsync(CreateFetcher(page, time), page, time, progress);

            ScheduleFetchException exception = await Assert.ThrowsAsync<ScheduleFetchException>(() => fetch);
            Assert.Equal("Timed out after 180 s", exception.Message);
            Assert.NotNull(shownAt);
            Assert.True(time.GetUtcNow() - shownAt.Value >= TimeSpan.FromSeconds(180));
            Assert.True(time.GetUtcNow() - start > TimeSpan.FromSeconds(180));
        }

        [Fact(DisplayName = "Stops with the browser's error when the navigation fails, without showing the page")]
        public async Task Fetch_NavigationFails_ThrowsWithError()
        {
            FakeTimeProvider time = new FakeTimeProvider();
            FakeBrowserPage page = new FakeBrowserPage(read => null)
            {
                AfterRead = (browser, read) => browser.CompleteNavigation(false, 0, "HostNameNotResolved"),
            };
            RecordingProgress<FetchProgress> progress = new RecordingProgress<FetchProgress>();

            Task<string> fetch = await RunAsync(CreateFetcher(page, time), page, time, progress);

            ScheduleFetchException exception = await Assert.ThrowsAsync<ScheduleFetchException>(() => fetch);
            Assert.Equal("The page could not be loaded: HostNameNotResolved.", exception.Message);
            Assert.False(exception.IsTimeout);
            Assert.Empty(progress.Reports);
        }

        [Fact(DisplayName = "Reports the HTTP status when the site answers with an error page")]
        public async Task Fetch_HttpError_ThrowsWithStatus()
        {
            FakeTimeProvider time = new FakeTimeProvider();
            FakeBrowserPage page = new FakeBrowserPage(read => null)
            {
                AfterRead = (browser, read) => browser.CompleteNavigation(false, 502, "Unknown"),
            };

            Task<string> fetch = await RunAsync(CreateFetcher(page, time), page, time, new RecordingProgress<FetchProgress>());

            ScheduleFetchException exception = await Assert.ThrowsAsync<ScheduleFetchException>(() => fetch);
            Assert.Equal("The page could not be loaded: HTTP 502.", exception.Message);
        }

        [Fact(DisplayName = "Ignores an aborted navigation, which comes from the app replacing its own navigation")]
        public async Task Fetch_ConnectionAborted_IsIgnored()
        {
            FakeTimeProvider time = new FakeTimeProvider();
            FakeBrowserPage page = new FakeBrowserPage(read => read >= 3 ? ScheduleText : null)
            {
                AfterRead = (browser, read) =>
                {
                    if (read == 1)
                    {
                        browser.CompleteNavigation(false, 0, "ConnectionAborted");
                    }
                },
            };
            RecordingProgress<FetchProgress> progress = new RecordingProgress<FetchProgress>();

            Task<string> fetch = await RunAsync(CreateFetcher(page, time), page, time, progress);

            Assert.Equal(ScheduleText, await fetch);
            Assert.Empty(progress.Reports);
        }

        [Fact(DisplayName = "Passes on the browser's start-up failure, such as a missing WebView2 Runtime, without navigating")]
        public async Task Fetch_BrowserUnavailable_Throws()
        {
            FakeTimeProvider time = new FakeTimeProvider();
            FakeBrowserPage page = new FakeBrowserPage(read => ScheduleText)
            {
                ReadyFailure = new ScheduleFetchException("The Microsoft Edge WebView2 Runtime is required to read the schedule."),
            };

            ScheduleFetchException exception = await Assert.ThrowsAsync<ScheduleFetchException>(
                () => CreateFetcher(page, time).FetchAsync(new RecordingProgress<FetchProgress>(), CancellationToken.None));

            Assert.Contains("WebView2 Runtime", exception.Message);
            Assert.Equal(0, page.Navigations);
        }

        [Fact(DisplayName = "Refuses to fetch before the window has attached the browser")]
        public async Task Fetch_NoBrowser_Throws()
        {
            await Assert.ThrowsAsync<ScheduleFetchException>(
                () => CreateFetcher(null, new FakeTimeProvider()).FetchAsync(new RecordingProgress<FetchProgress>(), CancellationToken.None));
        }

        [Fact(DisplayName = "Reads the schedule with a script that only reads DisconSchedule.fact and touches nothing else")]
        public void ReadScript_OnlyReadsTheScheduleObject()
        {
            Assert.Contains("DisconSchedule.fact", ScheduleFetcher.ReadScript);
            Assert.DoesNotContain("cookie", ScheduleFetcher.ReadScript, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("click", ScheduleFetcher.ReadScript, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("userAgent", ScheduleFetcher.ReadScript, StringComparison.OrdinalIgnoreCase);
        }
    }
}
