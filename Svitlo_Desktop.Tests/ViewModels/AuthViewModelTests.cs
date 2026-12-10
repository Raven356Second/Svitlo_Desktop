using Microsoft.Extensions.Logging.Abstractions;
using Svitlo_Desktop.Exceptions;
using Svitlo_Desktop.Services;
using Svitlo_Desktop.Tests.TestDoubles;
using Svitlo_Desktop.ViewModels;

namespace Svitlo_Desktop.Tests.ViewModels
{
    public class AuthViewModelTests
    {
        [Fact(DisplayName = "Sends no request and asks again when the two passwords differ on registration")]
        public async Task Register_PasswordsDiffer_SendsNothing()
        {
            FakeApiClient api = new FakeApiClient();
            AuthViewModel viewModel = new AuthViewModel(api, NullLogger<AuthViewModel>.Instance) { Login = "alice" };
            viewModel.Open(AuthScreen.Register, null);

            await viewModel.RegisterAsync("first password", "second password");

            Assert.Equal(AuthViewModel.PasswordsDoNotMatch, viewModel.ErrorText);
            Assert.Equal(0, api.AccountCalls);
            Assert.True(viewModel.IsOpen);
        }

        [Fact(DisplayName = "Shows the server's refusal, such as a taken login, and keeps the screen open")]
        public async Task Register_Refused_ShowsServerMessage()
        {
            FakeApiClient api = new FakeApiClient { AccountFailure = new ApiRequestException(409, "Login is already taken") };
            AuthViewModel viewModel = new AuthViewModel(api, NullLogger<AuthViewModel>.Instance) { Login = "alice" };
            viewModel.Open(AuthScreen.Register, null);

            await viewModel.RegisterAsync("long enough password", "long enough password");

            Assert.Equal("Login is already taken", viewModel.ErrorText);
            Assert.True(viewModel.IsOpen);
            Assert.False(viewModel.IsBusy);
        }

        [Fact(DisplayName = "Closes the screen and announces the sign-in when the credentials are accepted")]
        public async Task SignIn_Accepted_ClosesAndRaisesSignedIn()
        {
            FakeApiClient api = new FakeApiClient();
            AuthViewModel viewModel = new AuthViewModel(api, NullLogger<AuthViewModel>.Instance) { Login = "  alice  " };
            bool signedIn = false;
            viewModel.SignedIn += (sender, args) => signedIn = true;
            viewModel.Open(AuthScreen.SignIn, null);

            await viewModel.SignInAsync("correct horse battery");

            Assert.True(signedIn);
            Assert.False(viewModel.IsOpen);
            Assert.Equal("alice", api.LastLogin);
        }

        [Fact(DisplayName = "Shows \"Login or password is incorrect\" for refused credentials")]
        public async Task SignIn_Refused_ShowsMessage()
        {
            FakeApiClient api = new FakeApiClient { AccountFailure = new ApiRequestException(401, "Login or password is incorrect") };
            AuthViewModel viewModel = new AuthViewModel(api, NullLogger<AuthViewModel>.Instance) { Login = "alice" };
            viewModel.Open(AuthScreen.SignIn, null);

            await viewModel.SignInAsync("wrong");

            Assert.Equal("Login or password is incorrect", viewModel.ErrorText);
        }

        [Fact(DisplayName = "Refuses a password change whose confirmation differs, without calling the server")]
        public async Task ChangePassword_ConfirmationDiffers_SendsNothing()
        {
            FakeApiClient api = new FakeApiClient();
            AuthViewModel viewModel = new AuthViewModel(api, NullLogger<AuthViewModel>.Instance);
            viewModel.Open(AuthScreen.ChangePassword, null);

            await viewModel.ChangePasswordAsync("current password", "new password 1", "new password 2");

            Assert.Equal(AuthViewModel.PasswordsDoNotMatch, viewModel.ErrorText);
            Assert.Equal(0, api.AccountCalls);
        }

        [Fact(DisplayName = "Passes a session expiry during a password change to the main window and closes the screen")]
        public async Task ChangePassword_SessionExpired_ReportsConnectionFailure()
        {
            FakeApiClient api = new FakeApiClient { AccountFailure = new SessionExpiredException(SessionExpiredException.ExpiredMessage) };
            AuthViewModel viewModel = new AuthViewModel(api, NullLogger<AuthViewModel>.Instance);
            Exception? reported = null;
            viewModel.ConnectionFailed += (sender, exception) => reported = exception;
            viewModel.Open(AuthScreen.ChangePassword, null);

            await viewModel.ChangePasswordAsync("current password", "new password 1", "new password 1");

            Assert.IsType<SessionExpiredException>(reported);
            Assert.False(viewModel.IsOpen);
        }
    }
}
