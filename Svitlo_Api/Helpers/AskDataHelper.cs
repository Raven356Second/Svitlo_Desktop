using System.Globalization;
using System.Text;
using Svitlo_Api.Dto;
using Svitlo_Contracts.Ask;
using Svitlo_Contracts.Schedules;
using Svitlo_Core.Helpers;

namespace Svitlo_Api.Helpers
{
    /// <summary>Writes the query and schedule data as the plain text Claude answers from (FR-32, step 2).</summary>
    public static class AskDataHelper
    {
        /// <summary>
        /// One line per version, for example <c>2026-12-12 v3 (recorded 14:05): 08:00–11:30 Definite; 18:00–19:00 Possible</c>.
        /// A date without versions gets "no stored schedule", and a version without intervals "no outages".
        /// </summary>
        public static string FormatDays(IReadOnlyList<AskDayData> days)
        {
            StringBuilder text = new StringBuilder();
            foreach (AskDayData day in days)
            {
                string date = FormatDate(day.Date);
                if (day.Versions.Count == 0)
                {
                    text.Append(date).Append(": no stored schedule").Append('\n');
                    continue;
                }

                foreach (VersionDto version in day.Versions)
                {
                    string recorded = KyivTimeHelper.WallClock(version.RecordedAtUtc).ToString("HH:mm", CultureInfo.InvariantCulture);
                    text.Append(date)
                        .Append(" v").Append(version.Version.ToString(CultureInfo.InvariantCulture))
                        .Append(" (recorded ").Append(recorded).Append("): ")
                        .Append(FormatIntervals(version.Intervals))
                        .Append('\n');
                }
            }

            return text.ToString();
        }

        /// <summary>The date format Claude reads and writes, as in the query schema.</summary>
        public const string DateFormat = "yyyy-MM-dd";

        /// <summary>Formats a date as <see cref="DateFormat"/>, for example <c>2026-12-12</c>.</summary>
        public static string FormatDate(DateOnly date)
        {
            return date.ToString(DateFormat, CultureInfo.InvariantCulture);
        }

        /// <summary>Formats dates as <see cref="DateFormat"/>, joined with ", ".</summary>
        public static string FormatDates(IEnumerable<DateOnly> dates)
        {
            return string.Join(", ", dates.Select(FormatDate));
        }

        /// <summary>Describes the query in one line, for example <c>queue 3.1; dates 2026-12-12; window 18:00–24:00; kind Any; topic Outages</c>.</summary>
        public static string FormatQuery(AskQueryDto query)
        {
            return "queue " + query.Queue
                + "; dates " + FormatDates(query.Dates)
                + "; window " + DayGridHelper.FormatRange(query.FromCell, query.ToCell)
                + "; kind " + query.Kind
                + "; topic " + query.Topic;
        }

        private static string FormatIntervals(IReadOnlyList<IntervalDto> intervals)
        {
            if (intervals.Count == 0)
            {
                return "no outages";
            }

            return string.Join("; ", intervals.Select(interval => DayGridHelper.FormatInterval(interval.StartCell, interval.EndCell, interval.Kind.ToString())));
        }
    }
}
