using Svitlo_Desktop.Services.Interfaces;

namespace Svitlo_Desktop.Services
{
    /// <summary>
    /// Holds the browser page that the main window hosts. The window attaches it when it is created, because the WebView2
    /// control lives in the view (CLAUDE.md: code-behind holds only view concerns).
    /// </summary>
    public sealed class BrowserPageHost
    {
        public IBrowserPage? Page { get; private set; }

        public void Attach(IBrowserPage page)
        {
            Page = page;
        }
    }
}
