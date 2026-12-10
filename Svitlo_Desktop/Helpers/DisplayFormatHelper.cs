using System.Globalization;
using Svitlo_Core.Helpers;

namespace Svitlo_Desktop.Helpers
{
    /// <summary>Formats times for display, always in Europe/Kyiv whatever the PC's time zone (FR-12, NFR-9).</summary>
    public static class DisplayFormatHelper
    {
        public const string Missing = "—";

        private const string DateTimeFormat = "dd.MM.yyyy HH:mm";

        /// <summary>Formats a UTC instant as Kyiv wall-clock time, for example "03.12.2026 12:15".</summary>
        public static string KyivTimestamp(DateTimeOffset instant)
        {
            return KyivTimeHelper.WallClock(instant).ToString(DateTimeFormat, CultureInfo.InvariantCulture);
        }

        /// <summary>Formats a Kyiv wall-clock time, or "—" when there is none.</summary>
        public static string WallClock(DateTime? kyivTime)
        {
            return kyivTime == null ? Missing : kyivTime.Value.ToString(DateTimeFormat, CultureInfo.InvariantCulture);
        }

        public static string Date(DateOnly date)
        {
            return date.ToString("dd.MM.yyyy (ddd)", CultureInfo.InvariantCulture);
        }
    }
}
