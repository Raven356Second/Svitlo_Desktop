using System.Globalization;
using Svitlo_Core.Schedule;

namespace Svitlo_Core.Helpers
{
    /// <summary>
    /// The fixed grid of a schedule day: 48 half-hour cells in wall-clock time, also on daylight-saving days.
    /// Cell boundaries run from 0 (00:00) to 48 (24:00).
    /// </summary>
    public static class DayGridHelper
    {
        public const int CellsPerDay = 48;

        public const int HoursPerDay = 24;

        public const int MinutesPerCell = 30;

        /// <summary>
        /// Formats a cell boundary as "HH:mm". Boundary 48 is formatted as "24:00".
        /// </summary>
        public static string FormatBoundary(int boundary)
        {
            EnsureBoundary(boundary, nameof(boundary));
            int totalMinutes = boundary * MinutesPerCell;
            int hours = totalMinutes / 60;
            int minutes = totalMinutes % 60;
            return hours.ToString("00", CultureInfo.InvariantCulture) + ":" + minutes.ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Returns the wall-clock offset from midnight of a cell boundary. Boundary 48 is 24:00.
        /// </summary>
        public static TimeSpan ToTimeOfDay(int boundary)
        {
            EnsureBoundary(boundary, nameof(boundary));
            return TimeSpan.FromMinutes(boundary * MinutesPerCell);
        }

        /// <summary>
        /// Formats the range between two cell boundaries as "HH:mm–HH:mm".
        /// </summary>
        public static string FormatRange(int startBoundary, int endBoundary)
        {
            return FormatBoundary(startBoundary) + "–" + FormatBoundary(endBoundary);
        }

        /// <summary>Formats an interval as "HH:mm–HH:mm Kind", for example "08:00–11:30 Definite".</summary>
        public static string FormatInterval(int startBoundary, int endBoundary, string kindName)
        {
            return FormatRange(startBoundary, endBoundary) + " " + kindName;
        }

        /// <summary>
        /// Throws when the list does not hold exactly one state per cell of a day.
        /// </summary>
        public static void EnsureFullDay(IReadOnlyList<CellState> cells, string paramName)
        {
            ArgumentNullException.ThrowIfNull(cells, paramName);
            if (cells.Count != CellsPerDay)
            {
                throw new ArgumentException(
                    "A schedule day has exactly " + CellsPerDay + " cells, but " + cells.Count + " were given.",
                    paramName);
            }
        }

        private static void EnsureBoundary(int boundary, string paramName)
        {
            if (boundary < 0 || boundary > CellsPerDay)
            {
                throw new ArgumentOutOfRangeException(paramName, boundary, "A cell boundary must be between 0 and " + CellsPerDay + ".");
            }
        }
    }
}
