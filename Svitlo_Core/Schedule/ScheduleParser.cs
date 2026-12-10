using System.Globalization;
using System.Text.Json;
using Svitlo_Core.Exceptions;
using Svitlo_Core.Helpers;

namespace Svitlo_Core.Schedule
{
    /// <summary>
    /// Parses the schedule data published by the site (<c>DisconSchedule.fact</c>) into half-hour cells per queue and date.
    /// See docs/requirements.md, FR-7 and the PT-1 result.
    /// </summary>
    public static class ScheduleParser
    {
        private const string UpdateFormat = "dd.MM.yyyy HH:mm";

        /// <summary>
        /// Parses the JSON text of <c>DisconSchedule.fact</c>. Every day and queue is parsed independently:
        /// a broken entry is reported in <see cref="ParsedSchedule.Errors"/> and does not stop the others.
        /// </summary>
        /// <exception cref="ScheduleFormatException">The text is not JSON or has no "data" object.</exception>
        public static ParsedSchedule Parse(string json)
        {
            ArgumentNullException.ThrowIfNull(json);

            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(json);
            }
            catch (JsonException ex)
            {
                throw new ScheduleFormatException("The schedule data is not valid JSON.", ex);
            }

            using (document)
            {
                JsonElement root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object
                    || !root.TryGetProperty("data", out JsonElement data)
                    || data.ValueKind != JsonValueKind.Object)
                {
                    throw new ScheduleFormatException("The schedule data has no \"data\" object.");
                }

                List<DaySchedule> days = new List<DaySchedule>();
                List<DayParseError> errors = new List<DayParseError>();
                Dictionary<(string Queue, DateOnly Date), int> occurrences = new Dictionary<(string Queue, DateOnly Date), int>();
                foreach (JsonProperty dayProperty in data.EnumerateObject())
                {
                    ParseDay(dayProperty, days, errors, occurrences);
                }

                IReadOnlyList<DaySchedule> uniqueDays = RemoveDuplicates(days, errors, occurrences);
                return new ParsedSchedule(uniqueDays, errors, ReadUpdate(root), ReadToday(root));
            }
        }

        private static void ParseDay(
            JsonProperty dayProperty,
            List<DaySchedule> days,
            List<DayParseError> errors,
            Dictionary<(string Queue, DateOnly Date), int> occurrences)
        {
            string? keyError = TryReadDayKey(dayProperty.Name, out DateOnly date);
            if (keyError != null)
            {
                errors.Add(new DayParseError(null, null, keyError));
                return;
            }

            if (dayProperty.Value.ValueKind != JsonValueKind.Object)
            {
                errors.Add(new DayParseError(null, date, "Day " + dayProperty.Name + " is not an object."));
                return;
            }

            foreach (JsonProperty queueProperty in dayProperty.Value.EnumerateObject())
            {
                string? queue = QueuesHelper.FromSiteKey(queueProperty.Name);
                if (queue == null)
                {
                    errors.Add(new DayParseError(queueProperty.Name, date, "\"" + queueProperty.Name + "\" is not a known queue."));
                    continue;
                }

                occurrences.TryGetValue((queue, date), out int seenBefore);
                occurrences[(queue, date)] = seenBefore + 1;

                string? error = TryParseHours(queueProperty.Value, out CellState[] cells);
                if (error != null)
                {
                    errors.Add(new DayParseError(queue, date, error));
                    continue;
                }

                days.Add(new DaySchedule(queue, date, cells));
            }
        }

        /// <summary>
        /// Reads a day key: the Unix timestamp of 00:00 Europe/Kyiv on the schedule date, written without leading zeros.
        /// Returns an error message, or null on success.
        /// </summary>
        private static string? TryReadDayKey(string key, out DateOnly date)
        {
            date = default;
            if (!TryParseCanonicalNumber(key, out long unixSeconds))
            {
                return "Day key \"" + key + "\" is not a Unix timestamp.";
            }

            if (!KyivTimeHelper.TryDateFromUnixSeconds(unixSeconds, out date))
            {
                return "Day key \"" + key + "\" is out of range.";
            }

            if (KyivTimeHelper.StartOfDayUnixSeconds(date) != unixSeconds)
            {
                return "Day key \"" + key + "\" is not 00:00 in Europe/Kyiv.";
            }

            return null;
        }

        /// <summary>
        /// Drops every queue and date that occurs more than once in the data, whether or not its copies parsed, and reports
        /// one error for each, so that one set of data never yields two results, or a silently chosen one, for a queue and date.
        /// </summary>
        private static IReadOnlyList<DaySchedule> RemoveDuplicates(
            List<DaySchedule> days,
            List<DayParseError> errors,
            Dictionary<(string Queue, DateOnly Date), int> occurrences)
        {
            foreach (KeyValuePair<(string Queue, DateOnly Date), int> entry in occurrences)
            {
                if (entry.Value > 1)
                {
                    errors.Add(new DayParseError(entry.Key.Queue, entry.Key.Date, "The data has " + entry.Value + " entries for this queue and date."));
                }
            }

            return days.Where(day => occurrences[(day.Queue, day.Date)] == 1).ToList();
        }

        /// <summary>
        /// Parses a non-negative whole number written in plain invariant digits without leading zeros or signs.
        /// </summary>
        private static bool TryParseCanonicalNumber(string text, out long value)
        {
            return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value)
                && value.ToString(CultureInfo.InvariantCulture) == text;
        }

        /// <summary>
        /// Converts the hour object ("1".."24" to slot values) into 48 cells. Returns an error message, or null on success.
        /// </summary>
        private static string? TryParseHours(JsonElement hours, out CellState[] cells)
        {
            cells = new CellState[DayGridHelper.CellsPerDay];
            if (hours.ValueKind != JsonValueKind.Object)
            {
                return "The hours are not an object.";
            }

            bool[] seen = new bool[DayGridHelper.HoursPerDay + 1];
            foreach (JsonProperty hourProperty in hours.EnumerateObject())
            {
                if (!TryParseCanonicalNumber(hourProperty.Name, out long hourNumber)
                    || hourNumber < 1
                    || hourNumber > DayGridHelper.HoursPerDay)
                {
                    return "Unknown hour key \"" + hourProperty.Name + "\".";
                }

                int hour = (int)hourNumber;

                if (seen[hour])
                {
                    return "Hour " + hour + " appears more than once.";
                }

                string? value = hourProperty.Value.ValueKind == JsonValueKind.String ? hourProperty.Value.GetString() : null;
                if (value == null || !TryMapSlotValue(value, out CellState firstHalf, out CellState secondHalf))
                {
                    return "Unknown slot value \"" + hourProperty.Value.ToString() + "\" in hour " + hour + ".";
                }

                int firstCell = (hour - 1) * 2;
                cells[firstCell] = firstHalf;
                cells[firstCell + 1] = secondHalf;
                seen[hour] = true;
            }

            List<int> missing = new List<int>();
            for (int hour = 1; hour <= DayGridHelper.HoursPerDay; hour++)
            {
                if (!seen[hour])
                {
                    missing.Add(hour);
                }
            }

            if (missing.Count > 0)
            {
                return "Missing hours: " + string.Join(", ", missing) + ".";
            }

            return null;
        }

        /// <summary>
        /// Maps one hourly slot value to the states of its two half-hour cells (docs/requirements.md, FR-7 table).
        /// </summary>
        private static bool TryMapSlotValue(string value, out CellState firstHalf, out CellState secondHalf)
        {
            switch (value)
            {
                case "yes":
                    firstHalf = CellState.On;
                    secondHalf = CellState.On;
                    return true;
                case "no":
                    firstHalf = CellState.Definite;
                    secondHalf = CellState.Definite;
                    return true;
                case "maybe":
                    firstHalf = CellState.Possible;
                    secondHalf = CellState.Possible;
                    return true;
                case "first":
                    firstHalf = CellState.Definite;
                    secondHalf = CellState.On;
                    return true;
                case "second":
                    firstHalf = CellState.On;
                    secondHalf = CellState.Definite;
                    return true;
                case "mfirst":
                    firstHalf = CellState.Possible;
                    secondHalf = CellState.On;
                    return true;
                case "msecond":
                    firstHalf = CellState.On;
                    secondHalf = CellState.Possible;
                    return true;
                default:
                    firstHalf = CellState.On;
                    secondHalf = CellState.On;
                    return false;
            }
        }

        private static DateTime? ReadUpdate(JsonElement root)
        {
            if (!root.TryGetProperty("update", out JsonElement update) || update.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            string? text = update.GetString();
            if (DateTime.TryParseExact(text, UpdateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed))
            {
                return parsed;
            }

            return null;
        }

        private static DateOnly? ReadToday(JsonElement root)
        {
            if (!root.TryGetProperty("today", out JsonElement today)
                || today.ValueKind != JsonValueKind.Number
                || !today.TryGetInt64(out long unixSeconds)
                || !KyivTimeHelper.TryDateFromUnixSeconds(unixSeconds, out DateOnly date))
            {
                return null;
            }

            return date;
        }
    }
}
