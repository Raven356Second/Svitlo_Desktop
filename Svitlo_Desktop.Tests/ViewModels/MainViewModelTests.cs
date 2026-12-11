using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Svitlo_Contracts.Schedules;
using Svitlo_Core.Schedule;
using Svitlo_Desktop.Dto;
using Svitlo_Desktop.Exceptions;
using Svitlo_Desktop.Models;
using Svitlo_Desktop.Tests.Core.TestData;
using Svitlo_Desktop.Tests.TestDoubles;
using Svitlo_Desktop.ViewModels;

namespace Svitlo_Desktop.Tests.ViewModels
{
    public class MainViewModelTests
    {
        private static readonly DateOnly December2 = new DateOnly(2026, 12, 2);
        private static readonly DateOnly December3 = new DateOnly(2026, 12, 3);

        private readonly FakeApiClient _api = new FakeApiClient();
        private readonly FakeScheduleSource _source = new FakeScheduleSource { Json = File.ReadAllText(ScheduleJson.FixturePath) };
        private readonly InMemoryLocalSettingsStore _cache = new InMemoryLocalSettingsStore();
        private readonly FakeTimeProvider _time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero));

        private MainViewModel CreateViewModel()
        {
            AuthViewModel auth = new AuthViewModel(_api, NullLogger<AuthViewModel>.Instance);
            AskViewModel ask = new AskViewModel(_api, NullLogger<AskViewModel>.Instance);
            return new MainViewModel(_api, _source, _cache, auth, ask, _time, NullLogger<MainViewModel>.Instance);
        }

        private static IntervalDto Definite(int start, int end)
        {
            return new IntervalDto(start, end, IntervalKind.Definite);
        }

        private static IEnumerable<int> CellsWith(MainViewModel viewModel, CellChange change)
        {
            return viewModel.Cells.Where(cell => cell.Change == change).Select(cell => cell.Index);
        }

        private static async Task WaitUntilAsync(Func<bool> condition)
        {
            for (int attempt = 0; attempt < 200 && !condition(); attempt++)
            {
                await Task.Delay(10);
            }

            Assert.True(condition(), "The condition was not met in time.");
        }

        [Fact(DisplayName = "Gives the Ask panel the queue restored from the server")]
        public async Task Initialize_SignedIn_PassesQueueToAsk()
        {
            _api.ServerQueue = "3.2";
            MainViewModel viewModel = CreateViewModel();

            await viewModel.InitializeAsync();

            Assert.True(viewModel.IsSignedIn);
            Assert.Equal("3.2", viewModel.Ask.Queue);
        }

        [Fact(DisplayName = "Stops a running Ask answer and enters limited mode when the user signs out during it")]
        public async Task Ask_SignOut_StopsAndEntersLimitedMode()
        {
            _api.ServerQueue = "3.2";
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();
            TaskCompletionSource gate = new TaskCompletionSource();
            _api.AskGate = gate.Task;
            _api.AskEvents.Add(new AskText("First "));
            _api.AskEvents.Add(new AskText("second"));
            viewModel.Ask.Question = "коли?";
            Task asking = viewModel.Ask.AskCommand.ExecuteAsync(null);

            await viewModel.SignOutCommand.ExecuteAsync(null);
            gate.SetResult();
            await asking;

            Assert.Equal(ConnectionMode.NotSignedIn, viewModel.Mode);
            Assert.False(viewModel.IsSignedIn);
            Assert.False(viewModel.Ask.IsAsking);
            Assert.Equal("First ", viewModel.Ask.AnswerText);
        }

        [Fact(DisplayName = "Selects today's Kyiv date when it is listed")]
        public void ChooseDate_TodayListed_SelectsToday()
        {
            DateOnly? chosen = MainViewModel.ChooseDate(new[] { new DateOnly(2026, 12, 4), December3, December2 }, null, December3);

            Assert.Equal(December3, chosen);
        }

        [Fact(DisplayName = "Selects the newest date when today has no data")]
        public void ChooseDate_TodayMissing_SelectsNewest()
        {
            DateOnly? chosen = MainViewModel.ChooseDate(new[] { new DateOnly(2026, 12, 4), December2 }, null, December3);

            Assert.Equal(new DateOnly(2026, 12, 4), chosen);
        }

        [Fact(DisplayName = "Keeps the date the user was looking at when it is still listed")]
        public void ChooseDate_PreferredListed_KeepsIt()
        {
            DateOnly? chosen = MainViewModel.ChooseDate(new[] { December3, December2 }, December2, December3);

            Assert.Equal(December2, chosen);
        }

        [Fact(DisplayName = "Starts in \"Server not configured\" limited mode, with the cached queue, when no API address is set")]
        public async Task Initialize_NotConfigured_EntersLimitedMode()
        {
            _api.IsConfigured = false;
            _cache.WriteQueue("4.1");
            MainViewModel viewModel = CreateViewModel();

            await viewModel.InitializeAsync();

            Assert.Equal(ConnectionMode.NotConfigured, viewModel.Mode);
            Assert.StartsWith("Server not configured – ", viewModel.BannerText);
            Assert.False(viewModel.CanRetry);
            Assert.Equal("4.1", viewModel.SelectedQueue);
            Assert.True(viewModel.RefreshCommand.CanExecute(null));
        }

        [Fact(DisplayName = "Shows the server-unavailable banner with the reason and a Retry button when /health fails")]
        public async Task Initialize_ServerUnavailable_ShowsBannerWithReason()
        {
            _api.Health = new ServerHealth(false, "Database schema mismatch");
            MainViewModel viewModel = CreateViewModel();

            await viewModel.InitializeAsync();

            Assert.Equal(ConnectionMode.ServerUnavailable, viewModel.Mode);
            Assert.True(viewModel.IsBannerVisible);
            Assert.Equal("Database schema mismatch", viewModel.BannerDetail);
            Assert.True(viewModel.CanRetry);
            Assert.Equal(MainViewModel.HistoryUnavailableMessage, viewModel.HistoryMessage);
        }

        [Fact(DisplayName = "Shows no queue and disables Refresh when neither the server nor the cache has a queue")]
        public async Task Initialize_NoQueueAnywhere_ShowsSelectQueue()
        {
            MainViewModel viewModel = CreateViewModel();

            await viewModel.InitializeAsync();

            Assert.Null(viewModel.SelectedQueue);
            Assert.False(viewModel.RefreshCommand.CanExecute(null));
            Assert.Equal(MainViewModel.SelectQueueMessage, viewModel.TimelineMessage);
        }

        [Fact(DisplayName = "Restores the account's queue from the server, shows the latest version and lists the history")]
        public async Task Initialize_SignedIn_LoadsQueueDatesAndHistory()
        {
            _api.ServerQueue = "3.2";
            _cache.WriteQueue("4.1");
            _api.AddVersion("3.2", December2, 1, Definite(20, 24));
            _api.AddVersion("3.2", December3, 1, Definite(20, 24));
            _api.AddVersion("3.2", December3, 2, Definite(20, 28));
            MainViewModel viewModel = CreateViewModel();

            await viewModel.InitializeAsync();

            Assert.Equal(ConnectionMode.Online, viewModel.Mode);
            Assert.False(viewModel.IsBannerVisible);
            Assert.Equal("3.2", viewModel.SelectedQueue);
            Assert.Equal("3.2", _cache.Queue);
            Assert.Equal(new[] { December3, December2 }, viewModel.Dates);
            Assert.Equal(December3, viewModel.SelectedDate);
            Assert.Equal(new int?[] { 1, 2, null }, viewModel.History.Select(entry => entry.Version));
            Assert.Equal(2, viewModel.SelectedHistoryEntry?.Version);
            Assert.Equal(new[] { 24, 25, 26, 27 }, CellsWith(viewModel, CellChange.Added));
            Assert.True(viewModel.IsDiffShown);
        }

        [Fact(DisplayName = "Opens the sign-in screen at startup when the server is healthy and no session is saved")]
        public async Task Initialize_NoSession_OpensSignIn()
        {
            _api.Resume = ResumeResult.NoSession;
            MainViewModel viewModel = CreateViewModel();

            await viewModel.InitializeAsync();

            Assert.Equal(ConnectionMode.NotSignedIn, viewModel.Mode);
            Assert.True(viewModel.Auth.IsOpen);
            Assert.Equal(AuthScreen.SignIn, viewModel.Auth.Screen);
            Assert.True(viewModel.CanSignIn);
        }

        [Fact(DisplayName = "Says \"Session expired – sign in again\" when the saved session is rejected at startup")]
        public async Task Initialize_SessionExpired_ShowsReason()
        {
            _api.Resume = ResumeResult.Expired;
            MainViewModel viewModel = CreateViewModel();

            await viewModel.InitializeAsync();

            Assert.Equal(ConnectionMode.NotSignedIn, viewModel.Mode);
            Assert.Equal(SessionExpiredException.ExpiredMessage, viewModel.BannerDetail);
            Assert.Equal(SessionExpiredException.ExpiredMessage, viewModel.Auth.ErrorText);
        }

        [Fact(DisplayName = "Shows the live schedule without saving it when the user is not signed in")]
        public async Task Refresh_NotSignedIn_ShowsLiveDataWithoutSubmitting()
        {
            _api.Resume = ResumeResult.NoSession;
            _cache.WriteQueue("1.1");
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();

            await viewModel.RefreshCommand.ExecuteAsync(null);

            Assert.Equal("Live data shown – not saved (not signed in)", viewModel.StatusText);
            Assert.Equal(0, _api.Submissions);
            Assert.Equal(new[] { December3 }, viewModel.Dates);
            Assert.Equal(48, viewModel.Cells.Count);
            Assert.Empty(CellsWith(viewModel, CellChange.Added));
            Assert.Equal("03.12.2026 11:05", viewModel.SiteUpdatedText);
            Assert.Equal("03.12.2026 12:00", viewModel.FetchedAtText);
            Assert.Empty(viewModel.History);
            Assert.Equal(MainViewModel.HistoryUnavailableMessage, viewModel.HistoryMessage);
        }

        [Fact(DisplayName = "Submits the fetched schedule when signed in and counts the saved versions across queues")]
        public async Task Refresh_SignedIn_SubmitsAndReportsSavedCount()
        {
            _api.ServerQueue = "1.1";
            _api.SubmitResponse = new SubmitScheduleResponse(new[]
            {
                new DaySubmissionResult("1.1", December3, DaySubmissionStatus.Saved, 1, null),
                new DaySubmissionResult("2.1", December3, DaySubmissionStatus.Saved, 3, null),
                new DaySubmissionResult("3.1", December3, DaySubmissionStatus.Unchanged, 2, null),
            });
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();
            _api.AddVersion("1.1", December3, 1, Definite(2, 4));

            await viewModel.RefreshCommand.ExecuteAsync(null);

            Assert.Equal(1, _api.Submissions);
            Assert.Equal("Saved 2 new version(s)", viewModel.StatusText);
            Assert.Equal(new[] { December3 }, viewModel.Dates);
            Assert.Equal(MainViewModel.FirstVersionNote, viewModel.Note);
            Assert.NotNull(viewModel.LastRefreshText);
        }

        [Fact(DisplayName = "Says \"No changes\" when every day of the submission was unchanged or stale")]
        public async Task Refresh_NothingNew_SaysNoChanges()
        {
            _api.ServerQueue = "1.1";
            _api.SubmitResponse = new SubmitScheduleResponse(new[]
            {
                new DaySubmissionResult("1.1", December3, DaySubmissionStatus.Unchanged, 1, null),
                new DaySubmissionResult("1.2", December3, DaySubmissionStatus.Stale, 1, null),
            });
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();

            await viewModel.RefreshCommand.ExecuteAsync(null);

            Assert.Equal("No changes", viewModel.StatusText);
        }

        [Fact(DisplayName = "Switches to the server-unavailable banner and keeps the fetched schedule on screen when the submission cannot reach the server")]
        public async Task Refresh_SubmissionUnreachable_KeepsLiveData()
        {
            _api.ServerQueue = "1.1";
            _api.SubmitFailure = new ApiUnavailableException("Connection refused");
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();

            await viewModel.RefreshCommand.ExecuteAsync(null);

            Assert.Equal(ConnectionMode.ServerUnavailable, viewModel.Mode);
            Assert.Equal("Connection refused", viewModel.BannerDetail);
            Assert.Equal("Live data shown – not saved (server unavailable)", viewModel.StatusText);
            Assert.Equal(48, viewModel.Cells.Count);
            Assert.Equal(December3, viewModel.SelectedDate);
        }

        [Fact(DisplayName = "Shows the server's message, and stays online, when the submission is refused with 400")]
        public async Task Refresh_SubmissionRefused_ShowsErrorWithoutLimitedMode()
        {
            _api.ServerQueue = "1.1";
            _api.SubmitFailure = new ApiRequestException(400, "The fetch time is missing.");
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();

            await viewModel.RefreshCommand.ExecuteAsync(null);

            Assert.Equal("Error: The fetch time is missing.", viewModel.StatusText);
            Assert.Equal(ConnectionMode.Online, viewModel.Mode);
        }

        [Fact(DisplayName = "Shows \"Timed out after 30 s\" when the page did not deliver the schedule in time")]
        public async Task Refresh_Timeout_ShowsTimeout()
        {
            _cache.WriteQueue("1.1");
            _api.IsConfigured = false;
            _source.Failure = ScheduleFetchException.TimedOut(TimeSpan.FromSeconds(30));
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();

            await viewModel.RefreshCommand.ExecuteAsync(null);

            Assert.Equal("Timed out after 30 s", viewModel.StatusText);
            Assert.False(viewModel.IsRefreshing);
        }

        [Fact(DisplayName = "Retries the connection before fetching when the server was unavailable, then saves the data")]
        public async Task Refresh_AfterOutage_ReconnectsFirst()
        {
            _api.ServerQueue = "1.1";
            _api.Health = new ServerHealth(false, "Connection refused");
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();
            viewModel.SelectedQueue = "1.1";
            await viewModel.PendingLoad;
            _api.Health = new ServerHealth(true, null);

            await viewModel.RefreshCommand.ExecuteAsync(null);

            Assert.Equal(ConnectionMode.Online, viewModel.Mode);
            Assert.Equal(1, _api.Submissions);
        }

        [Fact(DisplayName = "Shows the selected version against the next lower one, and the first version without marks")]
        public async Task SelectHistoryEntry_ShowsDiffAgainstPrevious()
        {
            _api.ServerQueue = "1.1";
            _api.AddVersion("1.1", December3, 1, Definite(20, 24));
            _api.AddVersion("1.1", December3, 2);
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();

            Assert.Equal(new[] { 20, 21, 22, 23 }, CellsWith(viewModel, CellChange.Removed));
            viewModel.SelectedHistoryEntry = viewModel.History[0];
            await viewModel.PendingLoad;

            Assert.Equal(MainViewModel.FirstVersionNote, viewModel.Note);
            Assert.All(viewModel.Cells, cell => Assert.Equal(CellChange.Unchanged, cell.Change));
            Assert.Equal(CellState.Definite, viewModel.Cells[20].State);
        }

        [Fact(DisplayName = "Compares the first and the latest version for \"Whole day\", skipping the versions in between")]
        public async Task SelectWholeDay_ComparesFirstAndLatest()
        {
            _api.ServerQueue = "1.1";
            _api.AddVersion("1.1", December3, 1, Definite(20, 24));
            _api.AddVersion("1.1", December3, 2, Definite(20, 28));
            _api.AddVersion("1.1", December3, 3, Definite(24, 28));
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();

            viewModel.SelectedHistoryEntry = viewModel.History.Single(entry => entry.IsWholeDay);
            await viewModel.PendingLoad;

            Assert.Equal(new[] { 20, 21, 22, 23 }, CellsWith(viewModel, CellChange.Removed));
            Assert.Equal(new[] { 24, 25, 26, 27 }, CellsWith(viewModel, CellChange.Added));
        }

        [Fact(DisplayName = "Leaves an outage that was added and then removed again unmarked in \"Whole day\"")]
        public async Task SelectWholeDay_UndoneChange_IsUnmarked()
        {
            _api.ServerQueue = "1.1";
            _api.AddVersion("1.1", December3, 1, Definite(20, 24));
            _api.AddVersion("1.1", December3, 2, Definite(20, 28));
            _api.AddVersion("1.1", December3, 3, Definite(20, 24));
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();

            viewModel.SelectedHistoryEntry = viewModel.History.Single(entry => entry.IsWholeDay);
            await viewModel.PendingLoad;

            Assert.All(viewModel.Cells, cell => Assert.Equal(CellChange.Unchanged, cell.Change));
            Assert.Null(viewModel.Note);
            Assert.True(viewModel.IsDiffShown);
        }

        [Fact(DisplayName = "Says only one version was recorded when \"Whole day\" is selected for a day with one version")]
        public async Task SelectWholeDay_OneVersion_ShowsNote()
        {
            _api.ServerQueue = "1.1";
            _api.AddVersion("1.1", December3, 1, Definite(20, 24));
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();

            viewModel.SelectedHistoryEntry = viewModel.History.Single(entry => entry.IsWholeDay);
            await viewModel.PendingLoad;

            Assert.Equal(MainViewModel.OneVersionNote, viewModel.Note);
            Assert.All(viewModel.Cells, cell => Assert.Equal(CellChange.Unchanged, cell.Change));
        }

        [Fact(DisplayName = "Saves a newly selected queue to the cache and the server, and shows only that queue's dates")]
        public async Task SelectQueue_SignedIn_SavesAndReloads()
        {
            _api.ServerQueue = "1.1";
            _api.AddVersion("1.1", December3, 1, Definite(20, 24));
            _api.AddVersion("5.2", December2, 1, Definite(2, 4));
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();

            viewModel.SelectedQueue = "5.2";
            await viewModel.PendingLoad;

            Assert.Equal("5.2", _api.ServerQueue);
            Assert.Equal("5.2", _cache.Queue);
            Assert.Equal(new[] { December2 }, viewModel.Dates);
            Assert.Equal(December2, viewModel.SelectedDate);
        }

        [Fact(DisplayName = "Saves queues to the server one at a time, skipping one the user already changed, so the last choice wins")]
        public async Task SelectQueue_QuickChanges_ServerEndsWithLastChoice()
        {
            _api.ServerQueue = "1.1";
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();
            TaskCompletionSource release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _api.QueueSaveGate = release.Task;

            viewModel.SelectedQueue = "2.1";
            Task first = viewModel.PendingLoad;
            viewModel.SelectedQueue = "3.1";
            Task second = viewModel.PendingLoad;
            viewModel.SelectedQueue = "4.1";
            Task third = viewModel.PendingLoad;
            release.SetResult();
            await Task.WhenAll(first, second, third);

            Assert.Equal(new[] { "2.1", "4.1" }, _api.QueueSaves);
            Assert.Equal("4.1", _api.ServerQueue);
            Assert.Equal("4.1", viewModel.SelectedQueue);
        }

        [Fact(DisplayName = "Keeps the version list of the shown date when an earlier date's load finishes late")]
        public async Task SelectDate_LateEarlierLoad_DoesNotReplaceVersions()
        {
            _api.ServerQueue = "1.1";
            _api.AddVersion("1.1", December2, 1, Definite(20, 24));
            _api.AddVersion("1.1", December2, 2, Definite(20, 26));
            _api.AddVersion("1.1", December2, 3, Definite(20, 28));
            _api.AddVersion("1.1", December3, 1, Definite(2, 4));
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();
            TaskCompletionSource release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _api.VersionsGates[December2] = release.Task;

            viewModel.SelectedDate = December2;
            Task lateLoad = viewModel.PendingLoad;
            viewModel.SelectedDate = December3;
            await viewModel.PendingLoad;
            release.SetResult();
            await lateLoad;
            viewModel.SelectedHistoryEntry = viewModel.History.Single(entry => entry.IsWholeDay);
            await viewModel.PendingLoad;

            Assert.Equal(MainViewModel.OneVersionNote, viewModel.Note);
            Assert.DoesNotContain("Error", viewModel.StatusText ?? string.Empty, StringComparison.Ordinal);
        }

        [Fact(DisplayName = "Shows \"No data – press Refresh\" for a queue with no saved versions")]
        public async Task SelectQueue_NoVersions_ShowsNoData()
        {
            _api.ServerQueue = "6.2";
            MainViewModel viewModel = CreateViewModel();

            await viewModel.InitializeAsync();

            Assert.Empty(viewModel.Dates);
            Assert.Equal(MainViewModel.NoDataMessage, viewModel.TimelineMessage);
        }

        [Fact(DisplayName = "Saves the queue picked while signed out to the server after signing in, when the server has none")]
        public async Task SignIn_ServerHasNoQueue_SavesCurrentSelection()
        {
            _api.Resume = ResumeResult.NoSession;
            _cache.WriteQueue("4.1");
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();

            await viewModel.Auth.SignInAsync("secret password");
            await WaitUntilAsync(() => viewModel.Mode == ConnectionMode.Online && _api.ServerQueue != null);

            Assert.Equal("4.1", _api.ServerQueue);
            Assert.False(viewModel.Auth.IsOpen);
        }

        [Fact(DisplayName = "Signs out to the \"Not signed in\" banner and clears the history")]
        public async Task SignOut_ShowsNotSignedIn()
        {
            _api.ServerQueue = "1.1";
            _api.AddVersion("1.1", December3, 1, Definite(20, 24));
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();

            await viewModel.SignOutCommand.ExecuteAsync(null);

            Assert.Equal(1, _api.SignOuts);
            Assert.Equal(ConnectionMode.NotSignedIn, viewModel.Mode);
            Assert.StartsWith("Not signed in – ", viewModel.BannerText);
            Assert.Empty(viewModel.History);
        }

        [Fact(DisplayName = "Continues in \"Not signed in\" limited mode when the user skips signing in")]
        public async Task ContinueWithoutSignIn_StaysLimited()
        {
            _api.Resume = ResumeResult.NoSession;
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();

            viewModel.Auth.ContinueWithoutSignInCommand.Execute(null);

            Assert.False(viewModel.Auth.IsOpen);
            Assert.Equal(ConnectionMode.NotSignedIn, viewModel.Mode);
        }

        [Fact(DisplayName = "Shows the page only while the site shows a bot check, and hides it once the check is cleared")]
        public async Task Refresh_Challenge_ShowsPageUntilCleared()
        {
            _cache.WriteQueue("1.1");
            _api.IsConfigured = false;
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();
            Assert.False(viewModel.IsBrowserPanelVisible);
            TaskCompletionSource gate = new TaskCompletionSource();
            _source.ChallengeGate = gate.Task;

            Task refreshing = viewModel.RefreshCommand.ExecuteAsync(null);
            await WaitUntilAsync(() => viewModel.IsBrowserPanelVisible);
            Assert.Equal("Challenge – complete the check on the page", viewModel.StatusText);
            gate.SetResult();
            await refreshing;

            await WaitUntilAsync(() => !viewModel.IsBrowserPanelVisible);
        }

        [Fact(DisplayName = "Keeps the page open after a check times out, and hides it when a later refresh succeeds without a check")]
        public async Task Refresh_AfterTimedOutChallenge_HidesPageOnNextSuccess()
        {
            _cache.WriteQueue("1.1");
            _api.IsConfigured = false;
            MainViewModel viewModel = CreateViewModel();
            await viewModel.InitializeAsync();
            TaskCompletionSource gate = new TaskCompletionSource();
            _source.ChallengeGate = gate.Task;
            _source.Failure = ScheduleFetchException.TimedOut(TimeSpan.FromSeconds(30));

            Task refreshing = viewModel.RefreshCommand.ExecuteAsync(null);
            await WaitUntilAsync(() => viewModel.IsBrowserPanelVisible);
            gate.SetResult();
            await refreshing;
            Assert.Equal("Timed out after 30 s", viewModel.StatusText);
            Assert.True(viewModel.IsBrowserPanelVisible);

            _source.ChallengeGate = null;
            _source.Failure = null;
            await viewModel.RefreshCommand.ExecuteAsync(null);

            Assert.False(viewModel.IsBrowserPanelVisible);
        }

        [Fact(DisplayName = "Labels the timeline with the 24 hours 00 to 23")]
        public void HourLabels_Are00To23()
        {
            MainViewModel viewModel = CreateViewModel();

            Assert.Equal(24, viewModel.HourLabels.Count);
            Assert.Equal("00", viewModel.HourLabels[0]);
            Assert.Equal("23", viewModel.HourLabels[23]);
        }
    }
}
