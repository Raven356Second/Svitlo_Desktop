using System.Globalization;
using Svitlo_Contracts.Ask;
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

        /// <summary>
        /// Describes how the server understood an Ask question (FR-31), for example
        /// "Queue 3.1 · 12.12, 13.12 · 18:00–24:00 · outages".
        /// </summary>
        public static string AskQuery(AskQueryDto query)
        {
            List<string> parts = new List<string>
            {
                "Queue " + query.Queue,
                string.Join(", ", query.Dates.Select(date => date.ToString("dd.MM", CultureInfo.InvariantCulture))),
                query.FromCell == 0 && query.ToCell == DayGridHelper.CellsPerDay ? "whole day" : DayGridHelper.FormatRange(query.FromCell, query.ToCell),
            };
            if (query.Kind == AskOutageKind.Definite)
            {
                parts.Add("definite outages only");
            }
            else if (query.Kind == AskOutageKind.Possible)
            {
                parts.Add("possible outages only");
            }

            parts.Add(query.Topic == AskTopic.Power ? "power" : query.Topic == AskTopic.Changes ? "changes" : "outages");
            return string.Join(" · ", parts);
        }
    }
}
