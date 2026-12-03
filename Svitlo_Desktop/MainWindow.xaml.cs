using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace Svitlo_Desktop
{
    /// <summary>
    /// PT-2 spike (throwaway, see docs/requirements.md): loads the DTEK shutdowns page in WebView2 and logs
    /// the navigation result, the HTTP status, whether the schedule object exists and what the page shows.
    /// It does not change the user agent, touch cookies or interact with any challenge page.
    /// Start with "--auto" to run the hidden and visible checks automatically, and add "--exit" to close afterwards.
    /// </summary>
    public partial class MainWindow : Window
    {
        private const string ShutdownsUrl = "https://www.dtek-krem.com.ua/ua/shutdowns";

        private const string ProbeScript =
            "(() => {" +
            " const f = (typeof DisconSchedule !== 'undefined' && DisconSchedule) ? DisconSchedule.fact : null;" +
            " const days = (f && f.data) ? Object.keys(f.data) : [];" +
            " const queues = days.length > 0 ? Object.keys(f.data[days[0]] || {}).length : 0;" +
            " const text = document.body ? document.body.innerText.replace(/\\s+/g, ' ').trim() : '';" +
            " return JSON.stringify({ hasSchedule: !!(f && f.data), days: days.length, queues: queues," +
            " update: f ? f.update : null, title: document.title, readyState: document.readyState," +
            " bodyStart: text.slice(0, 160) });" +
            "})()";

        private readonly string _userDataFolder;
        private readonly string _logPath;
        private bool _isReady;
        private bool _isRunning;

        public MainWindow()
        {
            InitializeComponent();

            string baseFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Svitlo_Desktop");
            _userDataFolder = Path.Combine(baseFolder, "WebView2");
            _logPath = Path.Combine(baseFolder, "spike", "pt2-spike.log");
            Directory.CreateDirectory(Path.GetDirectoryName(_logPath)!);

            Loaded += OnLoaded;
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            Log("Spike started. User data folder: " + _userDataFolder);
            _isReady = await InitializeBrowserAsync();
            if (!_isReady)
            {
                return;
            }

            string[] args = Environment.GetCommandLineArgs();
            if (args.Contains("--auto"))
            {
                await RunAsync(false, TimeSpan.FromSeconds(30));
                await RunAsync(true, TimeSpan.FromSeconds(90));
                if (args.Contains("--exit"))
                {
                    Close();
                }
            }
        }

        private async Task<bool> InitializeBrowserAsync()
        {
            Browser.Visibility = Visibility.Collapsed;
            try
            {
                CoreWebView2Environment environment =
                    await CoreWebView2Environment.CreateAsync(null, _userDataFolder);
                Task initTask = Browser.EnsureCoreWebView2Async(environment);
                Task finished = await Task.WhenAny(initTask, Task.Delay(TimeSpan.FromSeconds(15)));
                bool initialisedWhileCollapsed = finished == initTask;
                if (!initialisedWhileCollapsed)
                {
                    Log("Init did not finish within 15 s while the control was collapsed. Making it visible to continue.");
                    Browser.Visibility = Visibility.Visible;
                }

                await initTask;
                Log("WebView2 ready. Runtime " + environment.BrowserVersionString
                    + ". Initialised while collapsed: " + initialisedWhileCollapsed + ".");
            }
            catch (Exception ex)
            {
                Log("WebView2 init failed: " + ex.GetType().Name + ": " + ex.Message);
                return false;
            }

            Browser.CoreWebView2.NavigationCompleted += OnNavigationCompleted;
            return true;
        }

        private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            Log("NavigationCompleted: success=" + e.IsSuccess
                + ", http=" + e.HttpStatusCode
                + ", webError=" + e.WebErrorStatus
                + ", url=" + Browser.CoreWebView2.Source);
        }

        private async Task RunAsync(bool visible, TimeSpan timeout)
        {
            if (!_isReady || _isRunning)
            {
                return;
            }

            _isRunning = true;
            string mode = visible ? "VISIBLE" : "HIDDEN";
            Browser.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            Log("--- " + mode + " run, timeout " + timeout.TotalSeconds + " s ---");

            Stopwatch stopwatch = Stopwatch.StartNew();
            Browser.CoreWebView2.Navigate(ShutdownsUrl);

            string lastProbe = string.Empty;
            bool found = false;
            while (stopwatch.Elapsed < timeout)
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
                string probe = await ProbeAsync();
                if (probe != lastProbe)
                {
                    Log("[" + mode + " +" + stopwatch.Elapsed.TotalSeconds.ToString("F0") + " s] probe: " + probe);
                    lastProbe = probe;
                }

                if (probe.Contains("\"hasSchedule\":true"))
                {
                    found = true;
                    break;
                }
            }

            string outcome = found ? "schedule object read" : "no schedule object within the timeout";
            Log(mode + " result: " + outcome + " after " + stopwatch.Elapsed.TotalSeconds.ToString("F0") + " s.");
            _isRunning = false;
        }

        private async Task<string> ProbeAsync()
        {
            try
            {
                string raw = await Browser.CoreWebView2.ExecuteScriptAsync(ProbeScript);
                string? decoded = JsonSerializer.Deserialize<string>(raw);
                return decoded ?? "null";
            }
            catch (Exception ex)
            {
                return "probe failed: " + ex.GetType().Name + ": " + ex.Message;
            }
        }

        private async void RunHidden_Click(object sender, RoutedEventArgs e)
        {
            await RunAsync(false, TimeSpan.FromSeconds(30));
        }

        private async void RunVisible_Click(object sender, RoutedEventArgs e)
        {
            await RunAsync(true, TimeSpan.FromSeconds(180));
        }

        private void TogglePanel_Click(object sender, RoutedEventArgs e)
        {
            bool isVisible = Browser.Visibility == Visibility.Visible;
            Browser.Visibility = isVisible ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Log(string message)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + message;
            LogBox.AppendText(line + Environment.NewLine);
            LogBox.ScrollToEnd();
            File.AppendAllText(_logPath, line + Environment.NewLine);
        }
    }
}
