namespace Svitlo_Core.Schedule
{
    /// <summary>
    /// Conversions to the Europe/Kyiv time zone, in which all schedule dates and times are expressed.
    /// </summary>
    public static class KyivTime
    {
        private static readonly string[] ZoneIds = { "Europe/Kyiv", "Europe/Kiev", "FLE Standard Time" };

        /// <summary>
        /// The Europe/Kyiv time zone.
        /// </summary>
        public static TimeZoneInfo Zone { get; } = FindZone();

        /// <summary>
        /// Returns the calendar date in Europe/Kyiv of a Unix timestamp in seconds.
        /// </summary>
        public static DateOnly DateFromUnixSeconds(long unixSeconds)
        {
            DateTimeOffset instant = DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
            DateTimeOffset kyiv = TimeZoneInfo.ConvertTime(instant, Zone);
            return DateOnly.FromDateTime(kyiv.DateTime);
        }

        /// <summary>
        /// Returns today's date in Europe/Kyiv for the given UTC instant.
        /// </summary>
        public static DateOnly Today(DateTimeOffset utcNow)
        {
            DateTimeOffset kyiv = TimeZoneInfo.ConvertTime(utcNow, Zone);
            return DateOnly.FromDateTime(kyiv.DateTime);
        }

        private static TimeZoneInfo FindZone()
        {
            foreach (string id in ZoneIds)
            {
                if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out TimeZoneInfo? zone))
                {
                    return zone;
                }
            }

            throw new TimeZoneNotFoundException("The Europe/Kyiv time zone is not available on this system.");
        }
    }
}
