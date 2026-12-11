using System.Globalization;
using Svitlo_Api.Dto;
using Svitlo_Contracts.Ask;
using Svitlo_Core.Helpers;

namespace Svitlo_Api.Helpers
{
    /// <summary>Checks the query Claude returned before anything uses it (FR-32, "Query checks").</summary>
    public static class AskQueryHelper
    {
        public const int MaxDates = 7;

        public const string Ukrainian = "uk";

        public const string English = "en";

        /// <summary>
        /// Returns a query with only valid values. An unknown queue becomes <paramref name="selectedQueue"/>, no valid date
        /// becomes <paramref name="today"/>, a missing or reversed time window becomes the whole day, and unknown kind, topic
        /// and language become Any, Outages and Ukrainian.
        /// </summary>
        public static AskQueryDto Check(AskQueryDraft draft, string selectedQueue, DateOnly today)
        {
            string queue = QueuesHelper.IsValid(draft.Queue) ? draft.Queue! : selectedQueue;
            List<DateOnly> dates = ParseDates(draft.Dates);
            if (dates.Count == 0)
            {
                dates.Add(today);
            }

            int fromCell = 0;
            int toCell = DayGridHelper.CellsPerDay;
            if (TryParseMinutes(draft.FromTime, out int fromMinutes) && TryParseMinutes(draft.ToTime, out int toMinutes))
            {
                int start = fromMinutes / DayGridHelper.MinutesPerCell;
                int end = (toMinutes + DayGridHelper.MinutesPerCell - 1) / DayGridHelper.MinutesPerCell;
                if (start < end)
                {
                    fromCell = start;
                    toCell = end;
                }
            }

            return new AskQueryDto(
                queue,
                dates,
                fromCell,
                toCell,
                ParseKind(draft.Kind),
                ParseTopic(draft.Topic),
                draft.Language == English ? English : Ukrainian);
        }

        private static List<DateOnly> ParseDates(IReadOnlyList<string>? values)
        {
            SortedSet<DateOnly> dates = new SortedSet<DateOnly>();
            if (values == null)
            {
                return new List<DateOnly>();
            }

            foreach (string value in values)
            {
                if (dates.Count == MaxDates)
                {
                    break;
                }

                if (DateOnly.TryParseExact(value, AskDataHelper.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
                {
                    dates.Add(date);
                }
            }

            return dates.ToList();
        }

        /// <summary>Parses "HH:mm" from 00:00 to 24:00 into minutes after midnight.</summary>
        private static bool TryParseMinutes(string? value, out int minutes)
        {
            minutes = 0;
            if (value == null || value.Length != 5 || value[2] != ':')
            {
                return false;
            }

            if (!int.TryParse(value.AsSpan(0, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int hours)
                || !int.TryParse(value.AsSpan(3, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int minute))
            {
                return false;
            }

            if (minute > 59)
            {
                return false;
            }

            minutes = (hours * 60) + minute;
            return minutes <= DayGridHelper.HoursPerDay * 60;
        }

        private static AskOutageKind ParseKind(string? value)
        {
            if (value == "definite")
            {
                return AskOutageKind.Definite;
            }

            if (value == "possible")
            {
                return AskOutageKind.Possible;
            }

            return AskOutageKind.Any;
        }

        private static AskTopic ParseTopic(string? value)
        {
            if (value == "power")
            {
                return AskTopic.Power;
            }

            if (value == "changes")
            {
                return AskTopic.Changes;
            }

            return AskTopic.Outages;
        }
    }
}
