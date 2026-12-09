using System.Globalization;
using System.Text.Json;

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
                foreach (JsonProperty dayProperty in data.EnumerateObject())
                {
                    ParseDay(dayProperty, days, errors);
                }

                return new ParsedSchedule(days, errors, ReadUpdate(root), ReadToday(root));
            }
        }

        private static void ParseDay(JsonProperty dayProperty, List<DaySchedule> days, List<DayParseError> errors)
        {
            if (!long.TryParse(dayProperty.Name, NumberStyles.None, CultureInfo.InvariantCulture, out long dayTimestamp))
            {
                errors.Add(new DayParseError(null, null, "Day key \"" + dayProperty.Name + "\" is not a Unix timestamp."));
                return;
            }

            DateOnly date = KyivTime.DateFromUnixSeconds(dayTimestamp);
            if (dayProperty.Value.ValueKind != JsonValueKind.Object)
            {
                errors.Add(new DayParseError(null, date, "Day " + dayProperty.Name + " is not an object."));
                return;
            }

            foreach (JsonProperty queueProperty in dayProperty.Value.EnumerateObject())
            {
                string? queue = Queues.FromSiteKey(queueProperty.Name);
                if (queue == null)
                {
                    errors.Add(new DayParseError(queueProperty.Name, date, "\"" + queueProperty.Name + "\" is not a known queue."));
                    continue;
                }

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
        /// Converts the hour object ("1".."24" to slot values) into 48 cells. Returns an error message, or null on success.
        /// </summary>
        private static string? TryParseHours(JsonElement hours, out CellState[] cells)
        {
            cells = new CellState[DayGrid.CellsPerDay];
            if (hours.ValueKind != JsonValueKind.Object)
            {
                return "The hours are not an object.";
            }

            bool[] seen = new bool[DayGrid.HoursPerDay + 1];
            foreach (JsonProperty hourProperty in hours.EnumerateObject())
            {
                if (!int.TryParse(hourProperty.Name, NumberStyles.None, CultureInfo.InvariantCulture, out int hour)
                    || hour < 1
                    || hour > DayGrid.HoursPerDay)
                {
                    return "Unknown hour key \"" + hourProperty.Name + "\".";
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
            for (int hour = 1; hour <= DayGrid.HoursPerDay; hour++)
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
            if (!root.TryGetProperty("today", out JsonElement today) || !today.TryGetInt64(out long unixSeconds))
            {
                return null;
            }

            return KyivTime.DateFromUnixSeconds(unixSeconds);
        }
    }
}
