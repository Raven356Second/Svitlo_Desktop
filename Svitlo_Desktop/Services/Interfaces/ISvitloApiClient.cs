using Svitlo_Contracts.Schedules;
using Svitlo_Desktop.Dto;

namespace Svitlo_Desktop.Services.Interfaces
{
    /// <summary>
    /// Every call from the desktop app to the API (FR-25). It also holds the session: the access token in memory and the
    /// refresh token in <see cref="ITokenStore"/> (FR-23). Calls that need a token renew an expired access token once and
    /// retry.
    /// </summary>
    /// <remarks>
    /// Failures: <see cref="Svitlo_Desktop.Exceptions.ApiUnavailableException"/> (no connection, timeout, 503), <see cref="Svitlo_Desktop.Exceptions.SessionExpiredException"/>
    /// (not signed in, or the session was rejected) and <see cref="Svitlo_Desktop.Exceptions.ApiRequestException"/> (any other error).
    /// </remarks>
    public interface ISvitloApiClient
    {
        bool IsConfigured { get; }

        bool IsSignedIn { get; }

        /// <summary>Calls <c>GET /health</c> with a 5 s timeout. Never throws except on cancellation.</summary>
        Task<ServerHealth> CheckHealthAsync(CancellationToken cancellationToken);

        Task<ResumeResult> ResumeSessionAsync(CancellationToken cancellationToken);

        Task SignInAsync(string login, string password, CancellationToken cancellationToken);

        Task RegisterAsync(string login, string password, CancellationToken cancellationToken);

        /// <summary>Forgets the session locally first, then asks the server to revoke it; server errors are ignored.</summary>
        Task SignOutAsync(CancellationToken cancellationToken);

        Task ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken cancellationToken);

        Task<SubmitScheduleResponse> SubmitScheduleAsync(string scheduleJson, DateTimeOffset fetchedAtUtc, CancellationToken cancellationToken);

        Task<IReadOnlyList<DateOnly>> GetDatesAsync(string queue, CancellationToken cancellationToken);

        Task<IReadOnlyList<VersionSummaryDto>> GetVersionsAsync(string queue, DateOnly date, CancellationToken cancellationToken);

        Task<VersionDto> GetVersionAsync(string queue, DateOnly date, int version, CancellationToken cancellationToken);

        Task<string?> GetSelectedQueueAsync(CancellationToken cancellationToken);

        Task SetSelectedQueueAsync(string queue, CancellationToken cancellationToken);

        /// <summary>
        /// Asks a question about the stored schedule (FR-31) and streams the answer: <see cref="AskUnderstood"/> first, then
        /// <see cref="AskText"/> pieces; a stream that stops early ends with <see cref="AskFailed"/>. Before the stream starts it
        /// throws <see cref="Svitlo_Desktop.Exceptions.AskUnavailableException"/> when the server has no Anthropic key, and
        /// otherwise fails like the other calls. The whole answer is limited to <c>Api:AskTimeoutSeconds</c>.
        /// </summary>
        IAsyncEnumerable<AskStreamEvent> AskAsync(string question, string queue, CancellationToken cancellationToken);
    }
}
