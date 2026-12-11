using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Svitlo_Contracts.Schedules;
using Svitlo_Core.Exceptions;
using Svitlo_Core.Helpers;
using Svitlo_Core.Schedule;
using Svitlo_Desktop.Dto;
using Svitlo_Desktop.Exceptions;
using Svitlo_Desktop.Helpers;
using Svitlo_Desktop.Models;
using Svitlo_Desktop.Services.Interfaces;

namespace Svitlo_Desktop.ViewModels
{
    /// <summary>
    /// The main window: queue and date selection, refresh, the timeline with diffs, the history, the status bar and limited
    /// mode (FR-3, FR-4, FR-11–FR-17, FR-24, FR-26); it also hosts the Ask panel (FR-31).
    /// </summary>
    public sealed partial class MainViewModel : ObservableObject
    {
        public const string SelectQueueMessage = "Select a queue";
        public const string NoDataMessage = "No data – press Refresh";
        public const string HistoryUnavailableMessage = "History unavailable – sign in and connect to the server";
        public const string FirstVersionNote = "First recorded version";
        public const string OneVersionNote = "Only one version recorded for this day";

        private const string LimitedSuffix = " – the schedule is shown live, nothing is saved and history is not available.";

        private readonly ISvitloApiClient _api;
        private readonly IScheduleSource _source;
        private readonly ILocalSettingsStore _localSettings;
        private readonly TimeProvider _time;
        private readonly ILogger<MainViewModel> _logger;

        private ParsedSchedule? _live;
        private DateTimeOffset? _liveFetchedAt;
        private IReadOnlyList<VersionSummaryDto> _versions = Array.Empty<VersionSummaryDto>();
        private bool _suppressSelectionHandlers;
        private CancellationTokenSource _loadCancellation = new CancellationTokenSource();
        private readonly SemaphoreSlim _queueSaveLock = new SemaphoreSlim(1, 1);

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsConnecting), nameof(IsBannerVisible), nameof(BannerText), nameof(CanRetry), nameof(CanSignIn), nameof(IsSignedIn))]
        [NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(RetryCommand), nameof(SignOutCommand), nameof(ChangePasswordCommand), nameof(ShowSignInCommand))]
        private ConnectionMode _mode = ConnectionMode.Connecting;

        [ObservableProperty]
        private string? _bannerDetail;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
        private string? _selectedQueue;

        [ObservableProperty]
        private DateOnly? _selectedDate;

        [ObservableProperty]
        private HistoryEntry? _selectedHistoryEntry;

        [ObservableProperty]
        private IReadOnlyList<TimelineCell> _cells = Array.Empty<TimelineCell>();

        [ObservableProperty]
        private IReadOnlyList<string> _lines = Array.Empty<string>();

        [ObservableProperty]
        private bool _isDiffShown;

        [ObservableProperty]
        private string? _timelineMessage = SelectQueueMessage;

        [ObservableProperty]
        private string? _note;

        [ObservableProperty]
        private string _fetchedAtText = DisplayFormatHelper.Missing;

        [ObservableProperty]
        private string _siteUpdatedText = DisplayFormatHelper.Missing;

        [ObservableProperty]
        private string? _historyMessage = HistoryUnavailableMessage;

        [ObservableProperty]
        private string _statusText = "Connecting to server…";

        [ObservableProperty]
        private string? _lastRefreshText;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(RetryCommand))]
        private bool _isRefreshing;

        [ObservableProperty]
        private bool _isBrowserPanelVisible;

        public MainViewModel(
            ISvitloApiClient api,
            IScheduleSource source,
            ILocalSettingsStore localSettings,
            AuthViewModel auth,
            AskViewModel ask,
            TimeProvider time,
            ILogger<MainViewModel> logger)
        {
            _api = api;
            _source = source;
            _localSettings = localSettings;
            _time = time;
            _logger = logger;
            Auth = auth;
            Auth.SignedIn += async (sender, args) => await RunSafelyAsync(OnSignedInAsync);
            Auth.ContinuedWithoutSignIn += (sender, args) => EnterLimitedMode(ConnectionMode.NotSignedIn, null);
            Auth.PasswordChanged += (sender, args) => StatusText = "Password changed";
            Auth.ConnectionFailed += (sender, exception) => HandleFailure(exception);
            Ask = ask;
            Ask.ConnectionFailed += (sender, exception) => HandleFailure(exception);
        }

        public AuthViewModel Auth { get; }

        /// <summary>The Ask panel (FR-31), shown only when signed in.</summary>
        public AskViewModel Ask { get; }

        public IReadOnlyList<string> Queues { get; } = QueuesHelper.All;

        /// <summary>The hour labels 00–23 above the 48 cells (FR-12).</summary>
        public IReadOnlyList<string> HourLabels { get; } =
            Enumerable.Range(0, DayGridHelper.HoursPerDay).Select(hour => hour.ToString("00", CultureInfo.InvariantCulture)).ToList();

        public ObservableCollection<DateOnly> Dates { get; } = new ObservableCollection<DateOnly>();

        public ObservableCollection<HistoryEntry> History { get; } = new ObservableCollection<HistoryEntry>();

        /// <summary>The load started by the last selection change, so tests and callers can wait for it.</summary>
        public Task PendingLoad { get; private set; } = Task.CompletedTask;

        public bool IsConnecting => Mode == ConnectionMode.Connecting;

        public bool IsSignedIn => Mode == ConnectionMode.Online;

        public bool IsBannerVisible => Mode != ConnectionMode.Online && Mode != ConnectionMode.Connecting;

        public bool CanRetry => Mode == ConnectionMode.ServerUnavailable;

        public bool CanSignIn => Mode == ConnectionMode.NotSignedIn;

        public string BannerText
        {
            get
            {
                switch (Mode)
                {
                    case ConnectionMode.ServerUnavailable:
                    case ConnectionMode.NotConfigured:
                    case ConnectionMode.NotSignedIn:
                        return ShortModeText(Mode) + LimitedSuffix;
                    default:
                        return string.Empty;
                }
            }
        }

        /// <summary>Runs the startup check after the window is shown (FR-1, FR-17, FR-23).</summary>
        public async Task InitializeAsync()
        {
            if (!_api.IsConfigured)
            {
                EnterLimitedMode(ConnectionMode.NotConfigured, null);
                RestoreCachedQueue();
                return;
            }

            await RunSafelyAsync(() => ConnectAsync(true));
        }

        /// <summary>
        /// Runs the health check and silent sign-in. Returns true when the app is online afterwards.
        /// </summary>
        private async Task<bool> ConnectAsync(bool offerSignIn)
        {
            Mode = ConnectionMode.Connecting;
            StatusText = "Connecting to server…";
            ServerHealth health = await _api.CheckHealthAsync(CancellationToken.None);
            if (!health.IsAvailable)
            {
                EnterLimitedMode(ConnectionMode.ServerUnavailable, health.Reason);
                RestoreCachedQueue();
                return false;
            }

            StatusText = "Signing in…";
            ResumeResult resume;
            try
            {
                resume = await _api.ResumeSessionAsync(CancellationToken.None);
            }
            catch (ApiUnavailableException ex)
            {
                EnterLimitedMode(ConnectionMode.ServerUnavailable, ex.Message);
                RestoreCachedQueue();
                return false;
            }

            if (resume == ResumeResult.Resumed)
            {
                await OnSignedInAsync();
                return Mode == ConnectionMode.Online;
            }

            string? detail = resume == ResumeResult.Expired ? SessionExpiredException.ExpiredMessage : null;
            EnterLimitedMode(ConnectionMode.NotSignedIn, detail);
            RestoreCachedQueue();
            if (offerSignIn)
            {
                Auth.Open(AuthScreen.SignIn, detail);
            }

            return false;
        }

        /// <summary>
        /// After sign-in: takes the server's queue, or saves the current one when the server has none (FR-26), then loads
        /// the dates.
        /// </summary>
        private async Task OnSignedInAsync()
        {
            Mode = ConnectionMode.Online;
            BannerDetail = null;
            StatusText = "Signed in";
            _logger.LogInformation("Left limited mode; signed in to the server.");
            string? serverQueue = await _api.GetSelectedQueueAsync(CancellationToken.None);
            if (QueuesHelper.IsValid(serverQueue))
            {
                SetQueueWithoutReload(serverQueue);
                _localSettings.WriteQueue(serverQueue!);
            }
            else if (SelectedQueue != null)
            {
                await SaveQueueToServerAsync(SelectedQueue);
            }

            await ReloadDatesAsync(null);
        }

        partial void OnModeChanged(ConnectionMode value)
        {
            if (value != ConnectionMode.Online)
            {
                Ask.Stop();
            }
        }

        private void EnterLimitedMode(ConnectionMode mode, string? detail)
        {
            if (Mode != mode)
            {
                _logger.LogWarning("Entered limited mode {Mode}: {Detail}", mode, detail ?? "no detail");
            }

            Mode = mode;
            BannerDetail = detail;
            StatusText = ShortModeText(mode);
            _versions = Array.Empty<VersionSummaryDto>();
            ShowLiveDates(SelectedDate);
        }

        private static string ShortModeText(ConnectionMode mode)
        {
            switch (mode)
            {
                case ConnectionMode.ServerUnavailable:
                    return "Server unavailable";
                case ConnectionMode.NotConfigured:
                    return "Server not configured";
                case ConnectionMode.NotSignedIn:
                    return "Not signed in";
                default:
                    return string.Empty;
            }
        }

        private void RestoreCachedQueue()
        {
            if (SelectedQueue == null)
            {
                string? cached = _localSettings.ReadQueue();
                if (cached != null)
                {
                    SetQueueWithoutReload(cached);
                    ShowLiveDates(null);
                }
            }
        }

        private void SetQueueWithoutReload(string? queue)
        {
            _suppressSelectionHandlers = true;
            try
            {
                SelectedQueue = queue;
            }
            finally
            {
                _suppressSelectionHandlers = false;
            }
        }

        private bool CanRefresh()
        {
            return !IsRefreshing && !IsConnecting && SelectedQueue != null;
        }

        /// <summary>Fetches, parses, submits when signed in, and shows the result (FR-4, FR-9, FR-16, FR-17).</summary>
        [RelayCommand(CanExecute = nameof(CanRefresh))]
        private async Task RefreshAsync()
        {
            IsRefreshing = true;
            try
            {
                if (Mode == ConnectionMode.ServerUnavailable)
                {
                    await RunSafelyAsync(() => ConnectAsync(false));
                }

                await RunSafelyAsync(RunRefreshAsync);
            }
            finally
            {
                IsRefreshing = false;
            }
        }

        private async Task RunRefreshAsync()
        {
            string queue = SelectedQueue!;
            Stopwatch stopwatch = Stopwatch.StartNew();
            _logger.LogInformation("Refresh started for queue {Queue}.", queue);
            StatusText = "Refreshing…";
            string json;
            try
            {
                Progress<FetchProgress> progress = new Progress<FetchProgress>(OnFetchProgress);
                json = await _source.FetchAsync(progress, CancellationToken.None);
            }
            catch (ScheduleFetchException ex)
            {
                StatusText = ex.IsTimeout ? ex.Message : "Error: " + ex.Message;
                _logger.LogWarning(ex, "Refresh for queue {Queue} failed after {Elapsed} ms.", queue, stopwatch.ElapsedMilliseconds);
                return;
            }

            DateTimeOffset fetchedAt = _time.GetUtcNow();
            try
            {
                _live = ScheduleParser.Parse(json);
                _liveFetchedAt = fetchedAt;
            }
            catch (ScheduleFormatException ex)
            {
                StatusText = "Error: " + ex.Message;
                _logger.LogWarning(ex, "The fetched schedule could not be parsed.");
                return;
            }

            LastRefreshText = "Last refresh: " + DisplayFormatHelper.KyivTimestamp(fetchedAt);
            if (Mode == ConnectionMode.Online)
            {
                await SubmitAsync(json, fetchedAt);
            }
            else
            {
                StatusText = Mode == ConnectionMode.ServerUnavailable
                    ? "Live data shown – not saved (server unavailable)"
                    : "Live data shown – not saved (not signed in)";
                ShowLiveDates(SelectedDate);
            }

            _logger.LogInformation("Refresh for queue {Queue} finished in {Elapsed} ms.", queue, stopwatch.ElapsedMilliseconds);
        }

        private async Task SubmitAsync(string json, DateTimeOffset fetchedAt)
        {
            SubmitScheduleResponse response;
            try
            {
                response = await _api.SubmitScheduleAsync(json, fetchedAt, CancellationToken.None);
            }
            catch (Exception ex) when (ex is ApiUnavailableException || ex is SessionExpiredException)
            {
                HandleFailure(ex);
                StatusText = Mode == ConnectionMode.ServerUnavailable
                    ? "Live data shown – not saved (server unavailable)"
                    : "Live data shown – not saved (not signed in)";
                return;
            }
            catch (ApiRequestException ex)
            {
                StatusText = "Error: " + ex.Message;
                _logger.LogWarning("The submission was refused (HTTP {Status}): {Message}", ex.StatusCode, ex.Message);
                return;
            }

            int saved = response.Results.Count(result => result.Status == DaySubmissionStatus.Saved);
            int unchanged = response.Results.Count(result => result.Status == DaySubmissionStatus.Unchanged);
            int stale = response.Results.Count(result => result.Status == DaySubmissionStatus.Stale);
            List<DaySubmissionResult> failed = response.Results
                .Where(result => result.Status == DaySubmissionStatus.Failed || result.Status == DaySubmissionStatus.ParseError)
                .ToList();
            _logger.LogInformation(
                "Submission: {Saved} saved, {Unchanged} unchanged, {Stale} stale, {Failed} failed.", saved, unchanged, stale, failed.Count);
            if (saved > 0)
            {
                StatusText = "Saved " + saved.ToString(CultureInfo.InvariantCulture) + " new version(s)";
            }
            else if (failed.Count > 0)
            {
                StatusText = "Error: " + (failed[0].Message ?? "a day could not be saved");
            }
            else
            {
                StatusText = "No changes";
            }

            await RunSafelyAsync(() => ReloadDatesAsync(SelectedDate));
        }

        private void OnFetchProgress(FetchProgress progress)
        {
            if (progress == FetchProgress.ChallengeShown)
            {
                IsBrowserPanelVisible = true;
                StatusText = "Challenge – complete the check on the page";
            }
            else if (progress == FetchProgress.ChallengeCleared)
            {
                IsBrowserPanelVisible = false;
                StatusText = "Refreshing…";
            }
        }

        private bool CanRetryConnection()
        {
            return Mode == ConnectionMode.ServerUnavailable && !IsRefreshing;
        }

        [RelayCommand(CanExecute = nameof(CanRetryConnection))]
        private async Task RetryAsync()
        {
            await RunSafelyAsync(() => ConnectAsync(false));
        }

        private bool CanShowSignIn()
        {
            return Mode == ConnectionMode.NotSignedIn;
        }

        [RelayCommand(CanExecute = nameof(CanShowSignIn))]
        private void ShowSignIn()
        {
            Auth.Open(AuthScreen.SignIn, null);
        }

        private bool CanUseAccount()
        {
            return Mode == ConnectionMode.Online;
        }

        [RelayCommand(CanExecute = nameof(CanUseAccount))]
        private void ChangePassword()
        {
            Auth.Open(AuthScreen.ChangePassword, null);
        }

        [RelayCommand(CanExecute = nameof(CanUseAccount))]
        private async Task SignOutAsync()
        {
            await _api.SignOutAsync(CancellationToken.None);
            EnterLimitedMode(ConnectionMode.NotSignedIn, null);
        }

        [RelayCommand]
        private void ToggleBrowserPanel()
        {
            IsBrowserPanelVisible = !IsBrowserPanelVisible;
        }

        partial void OnSelectedQueueChanged(string? value)
        {
            Ask.Queue = value;
            if (_suppressSelectionHandlers || value == null)
            {
                return;
            }

            _localSettings.WriteQueue(value);
            PendingLoad = RunSafelyAsync(async () =>
            {
                if (Mode == ConnectionMode.Online)
                {
                    await SaveQueueToServerAsync(value);
                    await ReloadDatesAsync(null);
                }
                else
                {
                    ShowLiveDates(null);
                }
            });
        }

        /// <summary>
        /// Saves the queue to the server one request at a time, skipping a queue the user has already changed again, so the
        /// server ends with the last selection even when the user switches quickly (FR-26).
        /// </summary>
        private async Task SaveQueueToServerAsync(string queue)
        {
            await _queueSaveLock.WaitAsync();
            try
            {
                if (queue == SelectedQueue)
                {
                    await _api.SetSelectedQueueAsync(queue, CancellationToken.None);
                }
            }
            finally
            {
                _queueSaveLock.Release();
            }
        }

        partial void OnSelectedDateChanged(DateOnly? value)
        {
            if (_suppressSelectionHandlers)
            {
                return;
            }

            PendingLoad = RunSafelyAsync(() => ShowDateAsync(value));
        }

        partial void OnSelectedHistoryEntryChanged(HistoryEntry? value)
        {
            if (_suppressSelectionHandlers || value == null)
            {
                return;
            }

            PendingLoad = RunSafelyAsync(() => ShowEntryAsync(value, NewLoadToken()));
        }

        /// <summary>Loads the dates of the selected queue from the server and selects one (FR-11).</summary>
        private async Task ReloadDatesAsync(DateOnly? preferred)
        {
            if (SelectedQueue == null || Mode != ConnectionMode.Online)
            {
                ShowLiveDates(preferred);
                return;
            }

            CancellationToken token = NewLoadToken();
            IReadOnlyList<DateOnly> dates = await _api.GetDatesAsync(SelectedQueue, token);
            token.ThrowIfCancellationRequested();
            ReplaceDates(dates.OrderByDescending(date => date), preferred);
            await ShowDateAsync(SelectedDate);
        }

        /// <summary>In limited mode: lists the dates of the last fetched data for the selected queue (FR-11, FR-17).</summary>
        private void ShowLiveDates(DateOnly? preferred)
        {
            History.Clear();
            HistoryMessage = HistoryUnavailableMessage;
            if (SelectedQueue == null)
            {
                ReplaceDates(Array.Empty<DateOnly>(), null);
                ShowMessage(SelectQueueMessage);
                return;
            }

            IEnumerable<DateOnly> dates = _live == null
                ? Array.Empty<DateOnly>()
                : _live.Days.Where(day => day.Queue == SelectedQueue).Select(day => day.Date).Distinct().OrderByDescending(date => date);
            ReplaceDates(dates, preferred);
            ShowLiveDay(SelectedDate);
        }

        private void ReplaceDates(IEnumerable<DateOnly> dates, DateOnly? preferred)
        {
            _suppressSelectionHandlers = true;
            try
            {
                Dates.Clear();
                foreach (DateOnly date in dates)
                {
                    Dates.Add(date);
                }

                SelectedDate = ChooseDate(Dates, preferred, KyivTimeHelper.Today(_time.GetUtcNow()));
            }
            finally
            {
                _suppressSelectionHandlers = false;
            }
        }

        /// <summary>
        /// Keeps the preferred date when it is listed; otherwise today in Kyiv when listed, otherwise the newest (FR-11).
        /// </summary>
        public static DateOnly? ChooseDate(IReadOnlyCollection<DateOnly> dates, DateOnly? preferred, DateOnly today)
        {
            if (preferred != null && dates.Contains(preferred.Value))
            {
                return preferred;
            }

            if (dates.Contains(today))
            {
                return today;
            }

            return dates.Count == 0 ? null : dates.Max();
        }

        private async Task ShowDateAsync(DateOnly? date)
        {
            if (Mode != ConnectionMode.Online)
            {
                ShowLiveDay(date);
                return;
            }

            History.Clear();
            HistoryMessage = null;
            if (SelectedQueue == null || date == null)
            {
                ShowMessage(SelectedQueue == null ? SelectQueueMessage : NoDataMessage);
                return;
            }

            CancellationToken token = NewLoadToken();
            IReadOnlyList<VersionSummaryDto> versions = await _api.GetVersionsAsync(SelectedQueue, date.Value, token);
            token.ThrowIfCancellationRequested();
            _versions = versions;
            if (_versions.Count == 0)
            {
                ShowMessage(NoDataMessage);
                return;
            }

            _suppressSelectionHandlers = true;
            try
            {
                foreach (VersionSummaryDto version in _versions.OrderBy(summary => summary.Version))
                {
                    History.Add(new HistoryEntry(version.Version, "Version " + version.Version.ToString(CultureInfo.InvariantCulture) + " · " + DisplayFormatHelper.KyivTimestamp(version.FetchedAtUtc)));
                }

                History.Add(HistoryEntry.WholeDay());
                SelectedHistoryEntry = History[History.Count - 2];
            }
            finally
            {
                _suppressSelectionHandlers = false;
            }

            await ShowEntryAsync(SelectedHistoryEntry!, token);
        }

        /// <summary>Shows a version with its diff against the next lower version, or the whole-day diff (FR-14, FR-15).</summary>
        private async Task ShowEntryAsync(HistoryEntry entry, CancellationToken token)
        {
            if (SelectedQueue == null || SelectedDate == null || _versions.Count == 0)
            {
                return;
            }

            string queue = SelectedQueue;
            DateOnly date = SelectedDate.Value;
            List<int> numbers = _versions.Select(summary => summary.Version).OrderBy(number => number).ToList();
            int currentNumber;
            int? previousNumber;
            string? note = null;
            if (entry.IsWholeDay)
            {
                currentNumber = numbers[numbers.Count - 1];
                previousNumber = numbers.Count > 1 ? numbers[0] : null;
                note = numbers.Count > 1 ? null : OneVersionNote;
            }
            else
            {
                currentNumber = entry.Version!.Value;
                List<int> lower = numbers.Where(number => number < currentNumber).ToList();
                previousNumber = lower.Count > 0 ? lower[lower.Count - 1] : null;
                note = previousNumber == null ? FirstVersionNote : null;
            }

            VersionDto current = await _api.GetVersionAsync(queue, date, currentNumber, token);
            VersionDto? previous = previousNumber == null ? null : await _api.GetVersionAsync(queue, date, previousNumber.Value, token);
            token.ThrowIfCancellationRequested();
            ShowDay(DayViewFactory.Create(ToCells(current), previous == null ? null : ToCells(previous)), note);
            FetchedAtText = DisplayFormatHelper.KyivTimestamp(current.FetchedAtUtc);
            SiteUpdatedText = DisplayFormatHelper.WallClock(current.SiteUpdatedAt);
        }

        private void ShowLiveDay(DateOnly? date)
        {
            DaySchedule? day = _live?.Days.FirstOrDefault(candidate => candidate.Queue == SelectedQueue && candidate.Date == date);
            if (day == null)
            {
                ShowMessage(SelectedQueue == null ? SelectQueueMessage : NoDataMessage);
                return;
            }

            ShowDay(DayViewFactory.Create(day.Cells, null), null);
            FetchedAtText = _liveFetchedAt == null ? DisplayFormatHelper.Missing : DisplayFormatHelper.KyivTimestamp(_liveFetchedAt.Value);
            SiteUpdatedText = DisplayFormatHelper.WallClock(_live!.SiteUpdatedAt);
        }

        private void ShowDay(DayView view, string? note)
        {
            Cells = view.Cells;
            Lines = view.Lines;
            IsDiffShown = view.IsDiff;
            Note = note;
            TimelineMessage = null;
        }

        private void ShowMessage(string message)
        {
            Cells = Array.Empty<TimelineCell>();
            Lines = Array.Empty<string>();
            IsDiffShown = false;
            Note = null;
            TimelineMessage = message;
            FetchedAtText = DisplayFormatHelper.Missing;
            SiteUpdatedText = DisplayFormatHelper.Missing;
        }

        /// <summary>Converts the API's intervals to cells with the core merge (FR-8).</summary>
        public static IReadOnlyList<CellState> ToCells(VersionDto version)
        {
            return IntervalMerger.ToCells(version.Intervals.Select(interval => new ShutdownInterval(interval.StartCell, interval.EndCell, (CellState)(int)interval.Kind)));
        }

        /// <summary>Cancels the previous load, so a slow answer for an earlier selection is not shown.</summary>
        private CancellationToken NewLoadToken()
        {
            _loadCancellation.Cancel();
            _loadCancellation.Dispose();
            _loadCancellation = new CancellationTokenSource();
            return _loadCancellation.Token;
        }

        /// <summary>Runs a UI action, turning every failure into a status message or a mode change (FR-16, FR-17).</summary>
        private async Task RunSafelyAsync(Func<Task> action)
        {
            try
            {
                await action();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                HandleFailure(ex);
            }
        }

        private void HandleFailure(Exception exception)
        {
            switch (exception)
            {
                case ApiUnavailableException:
                    EnterLimitedMode(ConnectionMode.ServerUnavailable, exception.Message);
                    break;
                case SessionExpiredException:
                    EnterLimitedMode(ConnectionMode.NotSignedIn, exception.Message);
                    break;
                case ApiRequestException:
                    StatusText = "Error: " + exception.Message;
                    _logger.LogWarning("An API call failed: {Message}", exception.Message);
                    break;
                default:
                    StatusText = "Error: " + exception.Message;
                    _logger.LogError(exception, "Unexpected error.");
                    break;
            }
        }
    }
}
