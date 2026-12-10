using System.Globalization;
using System.Text.Json.Nodes;

namespace Svitlo_Api.Tests.TestInfrastructure
{
    /// <summary>
    /// The real PT-1 sample (all 12 queues on 2026-12-03, update "03.12.2026 11:05") and edits of it for submission tests.
    /// </summary>
    public static class FixtureJson
    {
        public const string DayKey = "1796248800";

        public static readonly DateOnly Date = new DateOnly(2026, 12, 3);

        public static string Load()
        {
            return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "schedule-fact.json"));
        }

        /// <summary>Sets one hour of one queue, for example ("GPV1.1", 1, "no").</summary>
        public static string WithSlot(string json, string siteQueueKey, int hour, string value)
        {
            JsonNode root = JsonNode.Parse(json)!;
            root["data"]![DayKey]![siteQueueKey]![hour.ToString(CultureInfo.InvariantCulture)] = value;
            return root.ToJsonString();
        }

        /// <summary>Sets every hour of one queue to the same value.</summary>
        public static string WithAllHours(string json, string siteQueueKey, string value)
        {
            string result = json;
            for (int hour = 1; hour <= 24; hour++)
            {
                result = WithSlot(result, siteQueueKey, hour, value);
            }

            return result;
        }

        /// <summary>Replaces the site's update time, or removes it when <paramref name="update"/> is null.</summary>
        public static string WithUpdate(string json, string? update)
        {
            JsonObject root = JsonNode.Parse(json)!.AsObject();
            if (update == null)
            {
                root.Remove("update");
            }
            else
            {
                root["update"] = update;
            }

            return root.ToJsonString();
        }
    }
}
