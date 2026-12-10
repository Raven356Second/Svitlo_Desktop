using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Svitlo_Desktop.Helpers;

namespace Svitlo_Desktop.Services
{
    /// <summary>The page-load and challenge timeouts of a refresh (FR-5).</summary>
    public sealed class FetchSettings
    {
        public const int DefaultPageLoadSeconds = 30;

        public const int DefaultChallengeSeconds = 180;

        public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

        public FetchSettings(TimeSpan pageLoadTimeout, TimeSpan challengeTimeout)
        {
            PageLoadTimeout = pageLoadTimeout;
            ChallengeTimeout = challengeTimeout;
        }

        public TimeSpan PageLoadTimeout { get; }

        public TimeSpan ChallengeTimeout { get; }

        public static FetchSettings FromConfiguration(IConfiguration configuration, ILogger logger)
        {
            return new FetchSettings(
                SettingsReaderHelper.ReadSeconds(configuration, "Fetch:PageLoadTimeoutSeconds", DefaultPageLoadSeconds, logger),
                SettingsReaderHelper.ReadSeconds(configuration, "Fetch:ChallengeTimeoutSeconds", DefaultChallengeSeconds, logger));
        }
    }
}
