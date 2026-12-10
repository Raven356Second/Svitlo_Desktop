using System.Windows;
using Svitlo_Desktop.Services;
using Svitlo_Desktop.ViewModels;

namespace Svitlo_Desktop
{
    /// <summary>
    /// The main window. Its code-behind only hosts the WebView2 control: it hands the control to the fetcher through
    /// <see cref="BrowserPageHost"/> (CLAUDE.md, FR-5).
    /// </summary>
    public partial class MainWindow : Window
    {
        public MainWindow(MainViewModel viewModel, BrowserPageHost browserHost, AppPaths paths)
        {
            InitializeComponent();
            DataContext = viewModel;
            browserHost.Attach(new WebView2BrowserPage(Browser, paths.WebViewFolder));
        }
    }
}
