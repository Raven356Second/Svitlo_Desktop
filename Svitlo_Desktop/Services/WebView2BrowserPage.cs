using System.IO;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Svitlo_Desktop.Dto;
using Svitlo_Desktop.Exceptions;
using Svitlo_Desktop.Services.Interfaces;

namespace Svitlo_Desktop.Services
{
    /// <summary>
    /// <see cref="IBrowserPage"/> over the WebView2 control that the main window hosts (FR-5). It uses the user data folder
    /// <c>%LocalAppData%\Svitlo_Desktop\WebView2</c> and leaves the browser's user agent and cookies untouched (FR-6).
    /// </summary>
    public sealed class WebView2BrowserPage : IBrowserPage
    {
        private const string RuntimeDownloadUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";

        private readonly WebView2 _control;
        private readonly string _userDataFolder;
        private Task? _initialization;

        public WebView2BrowserPage(WebView2 control, string userDataFolder)
        {
            _control = control;
            _userDataFolder = userDataFolder;
        }

        public event EventHandler<BrowserNavigation>? NavigationCompleted;

        public Task EnsureReadyAsync(CancellationToken cancellationToken)
        {
            if (_initialization == null || _initialization.IsFaulted)
            {
                _initialization = InitializeAsync();
            }

            return _initialization.WaitAsync(cancellationToken);
        }

        public void Navigate(Uri url)
        {
            _control.CoreWebView2.Navigate(url.AbsoluteUri);
        }

        public Task<string> ExecuteScriptAsync(string script)
        {
            return _control.CoreWebView2.ExecuteScriptAsync(script);
        }

        private async Task InitializeAsync()
        {
            try
            {
                Directory.CreateDirectory(_userDataFolder);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw new ScheduleFetchException("The browser folder " + _userDataFolder + " could not be created: " + ex.Message, ex);
            }

            CoreWebView2Environment environment;
            try
            {
                environment = await CoreWebView2Environment.CreateAsync(null, _userDataFolder);
                await _control.EnsureCoreWebView2Async(environment);
            }
            catch (WebView2RuntimeNotFoundException ex)
            {
                throw new ScheduleFetchException(
                    "The Microsoft Edge WebView2 Runtime is required to read the schedule. Install it from " + RuntimeDownloadUrl + ".", ex);
            }

            _control.CoreWebView2.NavigationCompleted += OnNavigationCompleted;
        }

        private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            NavigationCompleted?.Invoke(this, new BrowserNavigation(e.IsSuccess, e.HttpStatusCode, e.WebErrorStatus.ToString()));
        }
    }
}
