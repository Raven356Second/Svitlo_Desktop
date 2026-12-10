using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Svitlo_Desktop.Exceptions;
using Svitlo_Desktop.Services.Interfaces;

namespace Svitlo_Desktop.ViewModels
{
    /// <summary>
    /// The Sign in, Register and Change password overlay (FR-22, FR-23, FR-27). Passwords arrive as method arguments from
    /// the view's password boxes, are sent once and are never stored or logged.
    /// </summary>
    public sealed partial class AuthViewModel : ObservableObject
    {
        public const string PasswordsDoNotMatch = "The passwords do not match.";

        private readonly ISvitloApiClient _api;
        private readonly ILogger<AuthViewModel> _logger;

        [ObservableProperty]
        private bool _isOpen;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(Title))]
        private AuthScreen _screen;

        [ObservableProperty]
        private string _login = string.Empty;

        [ObservableProperty]
        private string? _errorText;

        [ObservableProperty]
        private bool _isBusy;

        public AuthViewModel(ISvitloApiClient api, ILogger<AuthViewModel> logger)
        {
            _api = api;
            _logger = logger;
        }

        /// <summary>Raised after a successful sign-in or registration.</summary>
        public event EventHandler? SignedIn;

        /// <summary>Raised when the user chooses "Continue without signing in".</summary>
        public event EventHandler? ContinuedWithoutSignIn;

        /// <summary>Raised after a successful password change.</summary>
        public event EventHandler? PasswordChanged;

        /// <summary>Raised when a call fails for a reason the main window handles (server unavailable, session expired).</summary>
        public event EventHandler<Exception>? ConnectionFailed;

        public string Title
        {
            get
            {
                switch (Screen)
                {
                    case AuthScreen.Register:
                        return "Register";
                    case AuthScreen.ChangePassword:
                        return "Change password";
                    default:
                        return "Sign in";
                }
            }
        }

        public void Open(AuthScreen screen, string? message)
        {
            Screen = screen;
            ErrorText = message;
            IsOpen = true;
        }

        [RelayCommand]
        private void ShowRegister()
        {
            Screen = AuthScreen.Register;
            ErrorText = null;
        }

        [RelayCommand]
        private void ShowSignIn()
        {
            Screen = AuthScreen.SignIn;
            ErrorText = null;
        }

        [RelayCommand]
        private void ContinueWithoutSignIn()
        {
            IsOpen = false;
            ContinuedWithoutSignIn?.Invoke(this, EventArgs.Empty);
        }

        [RelayCommand]
        private void Close()
        {
            IsOpen = false;
        }

        public async Task SignInAsync(string password)
        {
            await RunAsync(async () =>
            {
                await _api.SignInAsync(Login.Trim(), password, CancellationToken.None);
                IsOpen = false;
                SignedIn?.Invoke(this, EventArgs.Empty);
            });
        }

        public async Task RegisterAsync(string password, string confirmation)
        {
            if (password != confirmation)
            {
                ErrorText = PasswordsDoNotMatch;
                return;
            }

            await RunAsync(async () =>
            {
                await _api.RegisterAsync(Login.Trim(), password, CancellationToken.None);
                IsOpen = false;
                SignedIn?.Invoke(this, EventArgs.Empty);
            });
        }

        public async Task ChangePasswordAsync(string currentPassword, string newPassword, string confirmation)
        {
            if (newPassword != confirmation)
            {
                ErrorText = PasswordsDoNotMatch;
                return;
            }

            await RunAsync(async () =>
            {
                await _api.ChangePasswordAsync(currentPassword, newPassword, CancellationToken.None);
                IsOpen = false;
                PasswordChanged?.Invoke(this, EventArgs.Empty);
            });
        }

        /// <summary>
        /// Runs an account call, showing API errors in the overlay. Server and session failures close the overlay for a
        /// change of password and are passed to the main window.
        /// </summary>
        private async Task RunAsync(Func<Task> action)
        {
            if (IsBusy)
            {
                return;
            }

            IsBusy = true;
            ErrorText = null;
            try
            {
                await action();
            }
            catch (ApiRequestException ex)
            {
                ErrorText = ex.Message;
                _logger.LogInformation("{Screen} was refused by the server (HTTP {Status}).", Screen, ex.StatusCode);
            }
            catch (ApiUnavailableException ex)
            {
                ErrorText = "Server unavailable: " + ex.Message;
                ConnectionFailed?.Invoke(this, ex);
            }
            catch (SessionExpiredException ex)
            {
                IsOpen = false;
                ConnectionFailed?.Invoke(this, ex);
            }
            catch (Exception ex)
            {
                ErrorText = "Error: " + ex.Message;
                _logger.LogError(ex, "{Screen} failed.", Screen);
            }
            finally
            {
                IsBusy = false;
            }
        }
    }
}
