using System.Windows;
using System.Windows.Controls;
using Svitlo_Desktop.ViewModels;

namespace Svitlo_Desktop.Views
{
    /// <summary>
    /// The account overlay. <see cref="PasswordBox.Password"/> cannot be bound, so the code-behind reads the boxes, passes
    /// the values to the view model and clears them when the attempt ends (FR-23, FR-30).
    /// </summary>
    public partial class AuthView : UserControl
    {
        public AuthView()
        {
            InitializeComponent();
        }

        private async void Submit_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not AuthViewModel viewModel)
            {
                return;
            }

            try
            {
                switch (viewModel.Screen)
                {
                    case AuthScreen.Register:
                        await viewModel.RegisterAsync(PasswordBox.Password, ConfirmPasswordBox.Password);
                        break;
                    case AuthScreen.ChangePassword:
                        await viewModel.ChangePasswordAsync(CurrentPasswordBox.Password, PasswordBox.Password, ConfirmPasswordBox.Password);
                        break;
                    default:
                        await viewModel.SignInAsync(PasswordBox.Password);
                        break;
                }
            }
            finally
            {
                PasswordBox.Clear();
                ConfirmPasswordBox.Clear();
                CurrentPasswordBox.Clear();
            }
        }
    }
}
