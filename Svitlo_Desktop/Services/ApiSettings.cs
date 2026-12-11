using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Svitlo_Desktop.Helpers;

namespace Svitlo_Desktop.Services
{
    /// <summary>
    /// The API address and timeouts (FR-1, FR-17, FR-25, FR-32). <see cref="BaseUrl"/> is null when <c>Api:BaseUrl</c> is
    /// missing or not an absolute https URL; the app then runs in limited mode case (b).
    /// </summary>
    public sealed class ApiSettings
    {
        public const int DefaultRequestTimeoutSeconds = 15;

        public const int DefaultAskTimeoutSeconds = 120;

        public static readonly TimeSpan HealthTimeout = TimeSpan.FromSeconds(5);

        public ApiSettings(Uri? baseUrl, TimeSpan requestTimeout)
            : this(baseUrl, requestTimeout, TimeSpan.FromSeconds(DefaultAskTimeoutSeconds))
        {
        }

        public ApiSettings(Uri? baseUrl, TimeSpan requestTimeout, TimeSpan askTimeout)
        {
            BaseUrl = baseUrl;
            RequestTimeout = requestTimeout;
            AskTimeout = askTimeout;
        }

        public Uri? BaseUrl { get; }

        public TimeSpan RequestTimeout { get; }

        /// <summary>The longest a whole Ask answer may take, from <c>Api:AskTimeoutSeconds</c> (FR-32).</summary>
        public TimeSpan AskTimeout { get; }

        public bool IsConfigured => BaseUrl != null;

        public static ApiSettings FromConfiguration(IConfiguration configuration, ILogger logger)
        {
            Uri? baseUrl = ParseBaseUrl(configuration["Api:BaseUrl"]);
            if (baseUrl == null)
            {
                logger.LogError("Api:BaseUrl is missing or is not an absolute https URL; the server is not configured.");
            }

            TimeSpan timeout = SettingsReaderHelper.ReadSeconds(configuration, "Api:RequestTimeoutSeconds", DefaultRequestTimeoutSeconds, logger);
            TimeSpan askTimeout = SettingsReaderHelper.ReadSeconds(configuration, "Api:AskTimeoutSeconds", DefaultAskTimeoutSeconds, logger);
            return new ApiSettings(baseUrl, timeout, askTimeout);
        }

        /// <summary>Returns the URL with a trailing slash, or null when it is not an absolute https URL.</summary>
        public static Uri? ParseBaseUrl(string? value)
        {
            if (string.IsNullOrWhiteSpace(value) || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out Uri? uri))
            {
                return null;
            }

            if (uri.Scheme != Uri.UriSchemeHttps)
            {
                return null;
            }

            string text = uri.AbsoluteUri;
            return text.EndsWith('/') ? uri : new Uri(text + "/");
        }
    }
}
