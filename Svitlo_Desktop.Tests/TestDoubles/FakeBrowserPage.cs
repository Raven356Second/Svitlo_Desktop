using System.Text.Json;
using Svitlo_Desktop.Dto;
using Svitlo_Desktop.Services.Interfaces;

namespace Svitlo_Desktop.Tests.TestDoubles
{
    /// <summary>
    /// A browser page whose read results are scripted per call, so <c>ScheduleFetcher</c> is tested without WebView2.
    /// </summary>
    internal sealed class FakeBrowserPage : IBrowserPage
    {
        private readonly Func<int, string?> _readResult;

        /// <param name="readResult">Given the 1-based read number, returns the schedule JSON, or null when the page has none.</param>
        public FakeBrowserPage(Func<int, string?> readResult)
        {
            _readResult = readResult;
        }

        public event EventHandler<BrowserNavigation>? NavigationCompleted;

        public int Reads { get; private set; }

        public int Navigations { get; private set; }

        /// <summary>Called after each read, for example to raise a navigation event.</summary>
        public Action<FakeBrowserPage, int>? AfterRead { get; set; }

        public Exception? ReadyFailure { get; set; }

        public Task EnsureReadyAsync(CancellationToken cancellationToken)
        {
            return ReadyFailure == null ? Task.CompletedTask : Task.FromException(ReadyFailure);
        }

        public void Navigate(Uri url)
        {
            Navigations++;
        }

        public Task<string> ExecuteScriptAsync(string script)
        {
            Reads++;
            string? json = _readResult(Reads);
            AfterRead?.Invoke(this, Reads);
            return Task.FromResult(JsonSerializer.Serialize(json));
        }

        public void CompleteNavigation(bool isSuccess, int httpStatus = 200, string errorStatus = "Unknown")
        {
            NavigationCompleted?.Invoke(this, new BrowserNavigation(isSuccess, httpStatus, errorStatus));
        }
    }
}
