using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Svitlo_Desktop.Helpers
{
    /// <summary>
    /// Reads configuration values that fall back to a default, with a logged warning, when they are invalid.
    /// </summary>
    public static class SettingsReaderHelper
    {
        /// <summary>
        /// Reads a positive whole number of seconds. A missing, non-numeric, zero or negative value gives the default and
        /// logs a warning (FR-5, FR-25).
        /// </summary>
        public static TimeSpan ReadSeconds(IConfiguration configuration, string key, int defaultSeconds, ILogger logger)
        {
            string? raw = configuration[key];
            if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seconds) && seconds > 0)
            {
                return TimeSpan.FromSeconds(seconds);
            }

            logger.LogWarning("Setting {Key} is missing or invalid; using the default of {Seconds} s.", key, defaultSeconds);
            return TimeSpan.FromSeconds(defaultSeconds);
        }
    }
}
