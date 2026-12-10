using System.Text;
using Svitlo_Api.Dto;

namespace Svitlo_Api.Services
{
    /// <summary>
    /// The administrator command <c>Svitlo_Api reset-password &lt;login&gt;</c> (FR-28). The new password is read twice
    /// from the console without echo, so it never appears in the command line, the console history or a log.
    /// </summary>
    public static class PasswordResetCommand
    {
        public const string Name = "reset-password";

        /// <summary>Runs the command and returns the process exit code.</summary>
        public static async Task<int> RunAsync(IServiceProvider services, string[] args)
        {
            if (args.Length != 2)
            {
                Console.Error.WriteLine("Usage: Svitlo_Api " + Name + " <login>");
                return 2;
            }

            string password = ReadHidden("New password: ");
            string confirmation = ReadHidden("Confirm new password: ");
            if (!string.Equals(password, confirmation, StringComparison.Ordinal))
            {
                Console.Error.WriteLine("The passwords do not match. Nothing was changed.");
                return 1;
            }

            using (IServiceScope scope = services.CreateScope())
            {
                AccountService accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
                AuthOutcome outcome = await accounts.ResetPasswordAsync(args[1], password, CancellationToken.None);
                switch (outcome.Status)
                {
                    case AuthStatus.Success:
                        Console.WriteLine("The password was reset. Every session of the account was signed out.");
                        return 0;
                    case AuthStatus.InvalidInput:
                        Console.Error.WriteLine(outcome.Error);
                        return 1;
                    default:
                        Console.Error.WriteLine("No account has that login. Nothing was changed.");
                        return 1;
                }
            }
        }

        private static string ReadHidden(string prompt)
        {
            Console.Write(prompt);
            if (Console.IsInputRedirected)
            {
                string line = Console.ReadLine() ?? string.Empty;
                Console.WriteLine();
                return line;
            }

            StringBuilder text = new StringBuilder();
            while (true)
            {
                ConsoleKeyInfo key = Console.ReadKey(intercept: true);
                if (key.Key == ConsoleKey.Enter)
                {
                    break;
                }

                if (key.Key == ConsoleKey.Backspace)
                {
                    if (text.Length > 0)
                    {
                        text.Length--;
                    }

                    continue;
                }

                if (!char.IsControl(key.KeyChar))
                {
                    text.Append(key.KeyChar);
                }
            }

            Console.WriteLine();
            return text.ToString();
        }
    }
}
