using System.IO;

namespace Svitlo_Desktop.Services
{
    /// <summary>
    /// The files and folders the desktop app keeps under one base folder, by default
    /// <c>%LocalAppData%\Svitlo_Desktop</c> (FR-30). Tests pass a temporary folder.
    /// </summary>
    public sealed class AppPaths
    {
        public AppPaths(string baseFolder)
        {
            BaseFolder = baseFolder;
        }

        public string BaseFolder { get; }

        /// <summary>The local queue cache (FR-26).</summary>
        public string SettingsFile => Path.Combine(BaseFolder, "settings.json");

        /// <summary>The DPAPI-encrypted refresh token (FR-23).</summary>
        public string SessionFile => Path.Combine(BaseFolder, "session.dat");

        /// <summary>The WebView2 user data folder (FR-5).</summary>
        public string WebViewFolder => Path.Combine(BaseFolder, "WebView2");

        public string LogsFolder => Path.Combine(BaseFolder, "logs");

        public static AppPaths ForCurrentUser()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return new AppPaths(Path.Combine(localAppData, "Svitlo_Desktop"));
        }
    }
}
