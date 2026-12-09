using System.Text;

namespace Svitlo_Desktop.Tests.Core.TestData
{
    /// <summary>
    /// Builds schedule JSON in the site's format (see Fixtures/schedule-fact.json) for parser tests.
    /// </summary>
    internal static class ScheduleJson
    {
        /// <summary>2026-12-03 00:00 Europe/Kyiv.</summary>
        public const long December3 = 1796248800;

        /// <summary>2026-12-04 00:00 Europe/Kyiv.</summary>
        public const long December4 = 1796335200;

        /// <summary>2026-10-25 00:00 Europe/Kyiv, a 25-hour day (clocks go back).</summary>
        public const long October25 = 1792875600;

        public static string FixturePath
        {
            get { return Path.Combine(AppContext.BaseDirectory, "Fixtures", "schedule-fact.json"); }
        }

        /// <summary>
        /// Returns a day object for one queue with all 24 hours "yes", except the given overrides.
        /// Hours listed in <paramref name="omitHours"/> are left out.
        /// </summary>
        public static string Hours(IReadOnlyDictionary<int, string>? overrides = null, IReadOnlyCollection<int>? omitHours = null)
        {
            List<string> entries = new List<string>();
            for (int hour = 1; hour <= 24; hour++)
            {
                if (omitHours != null && omitHours.Contains(hour))
                {
                    continue;
                }

                string value = "yes";
                if (overrides != null && overrides.TryGetValue(hour, out string? overridden))
                {
                    value = overridden;
                }

                entries.Add("\"" + hour + "\": \"" + value + "\"");
            }

            return "{ " + string.Join(", ", entries) + " }";
        }

        /// <summary>
        /// Wraps queue entries ("GPV1.1" to an hours object) per day key into a complete document.
        /// </summary>
        public static string Document(IReadOnlyDictionary<long, IReadOnlyDictionary<string, string>> days, string? update = "03.12.2026 11:05")
        {
            StringBuilder json = new StringBuilder();
            json.Append("{ \"data\": { ");
            List<string> dayEntries = new List<string>();
            foreach (KeyValuePair<long, IReadOnlyDictionary<string, string>> day in days)
            {
                List<string> queueEntries = new List<string>();
                foreach (KeyValuePair<string, string> queue in day.Value)
                {
                    queueEntries.Add("\"" + queue.Key + "\": " + queue.Value);
                }

                dayEntries.Add("\"" + day.Key + "\": { " + string.Join(", ", queueEntries) + " }");
            }

            json.Append(string.Join(", ", dayEntries)).Append(" }");
            if (update != null)
            {
                json.Append(", \"update\": \"").Append(update).Append('"');
            }

            json.Append(" }");
            return json.ToString();
        }

        /// <summary>
        /// A document with one day and one queue.
        /// </summary>
        public static string SingleQueue(long dayKey, string siteKey, string hours)
        {
            Dictionary<string, string> queues = new Dictionary<string, string> { { siteKey, hours } };
            Dictionary<long, IReadOnlyDictionary<string, string>> days = new Dictionary<long, IReadOnlyDictionary<string, string>> { { dayKey, queues } };
            return Document(days);
        }
    }
}
