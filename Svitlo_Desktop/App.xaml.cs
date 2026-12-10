using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Svitlo_Desktop.Services;
using Svitlo_Desktop.ViewModels;

namespace Svitlo_Desktop
{
    /// <summary>
    /// Starts the host, shows the main window from DI and then runs the startup check (FR-1). Stops and disposes the host on
    /// exit.
    /// </summary>
    public partial class App : Application
    {
        private IHost? _host;

        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            string settingsFile = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
            if (!File.Exists(settingsFile))
            {
                MessageBox.Show("The settings file " + settingsFile + " is missing.", "Svitlo", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
                return;
            }

            try
            {
                _host = AppHost.Build(e.Args, AppPaths.ForCurrentUser());
                await _host.StartAsync();
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is FormatException || ex is IOException)
            {
                MessageBox.Show("The settings could not be read: " + ex.Message, "Svitlo", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
                return;
            }
            catch (Exception ex)
            {
                // Anything else, such as no access to the app's data folder, would otherwise end the app without a message.
                MessageBox.Show("Svitlo could not start: " + ex.Message, "Svitlo", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
                return;
            }

            DispatcherUnhandledException += OnDispatcherUnhandledException;
            MainWindow window = _host.Services.GetRequiredService<MainWindow>();
            MainWindow = window;
            window.Show();
            await _host.Services.GetRequiredService<MainViewModel>().InitializeAsync();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (_host != null)
            {
                _host.StopAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
                _host.Dispose();
            }

            base.OnExit(e);
        }

        /// <summary>Logs an unexpected exception and keeps the app running (FR-16).</summary>
        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            if (_host == null)
            {
                return;
            }

            _host.Services.GetRequiredService<ILogger<App>>().LogError(e.Exception, "Unhandled exception.");
            _host.Services.GetRequiredService<MainViewModel>().StatusText = "Error: " + e.Exception.Message;
            e.Handled = true;
        }
    }
}
