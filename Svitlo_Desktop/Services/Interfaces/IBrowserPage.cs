using Svitlo_Desktop.Dto;

namespace Svitlo_Desktop.Services.Interfaces
{
    /// <summary>
    /// The browser that loads the site, reduced to what <see cref="ScheduleFetcher"/> needs, so the fetcher is tested
    /// without WebView2 (NFR-5). It exposes no WebView2 types.
    /// </summary>
    public interface IBrowserPage
    {
        event EventHandler<BrowserNavigation>? NavigationCompleted;

        /// <summary>Prepares the browser. Throws <see cref="Svitlo_Desktop.Exceptions.ScheduleFetchException"/> when it cannot be used.</summary>
        Task EnsureReadyAsync(CancellationToken cancellationToken);

        void Navigate(Uri url);

        /// <summary>Runs a script in the page and returns its result encoded as JSON, for example <c>"null"</c>.</summary>
        Task<string> ExecuteScriptAsync(string script);
    }
}
