namespace Svitlo_Core.Helpers
{
    /// <summary>
    /// Conversions to the Europe/Kyiv time zone, in which all schedule dates and times are expressed.
    /// </summary>
    public static class KyivTimeHelper
    {
        private static readonly string[] ZoneIds = { "Europe/Kyiv", "Europe/Kiev", "FLE Standard Time" };

        private static readonly long MinUnixSeconds = DateTimeOffset.MinValue.ToUnixTimeSeconds();

        private static readonly long MaxUnixSeconds = DateTimeOffset.MaxValue.ToUnixTimeSeconds();

        private static readonly DateOnly UnixEpochDate = new DateOnly(1970, 1, 1);

        /// <summary>
        /// The Europe/Kyiv time zone.
        /// </summary>
        public static TimeZoneInfo Zone { get; } = FindZone();

        /// <summary>
        /// Returns today's date in Europe/Kyiv for the given instant.
        /// </summary>
        public static DateOnly Today(DateTimeOffset instant)
        {
            return DateOnly.FromDateTime(WallClock(instant));
        }

        /// <summary>
        /// Returns the Europe/Kyiv wall-clock date and time of the given instant, with <see cref="DateTimeKind.Unspecified"/>.
        /// </summary>
        public static DateTime WallClock(DateTimeOffset instant)
        {
            return TimeZoneInfo.ConvertTime(instant, Zone).DateTime;
        }

        /// <summary>
        /// Returns the calendar date in Europe/Kyiv of a Unix timestamp in seconds.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The timestamp is outside the range of <see cref="DateTimeOffset"/>.</exception>
        public static DateOnly DateFromUnixSeconds(long unixSeconds)
        {
            return Today(DateTimeOffset.FromUnixTimeSeconds(unixSeconds));
        }

        /// <summary>
        /// Gets the Europe/Kyiv date of a Unix timestamp in seconds. Returns false when the timestamp is out of range.
        /// </summary>
        public static bool TryDateFromUnixSeconds(long unixSeconds, out DateOnly date)
        {
            if (unixSeconds < MinUnixSeconds || unixSeconds > MaxUnixSeconds)
            {
                date = default;
                return false;
            }

            date = DateFromUnixSeconds(unixSeconds);
            return true;
        }

        /// <summary>
        /// Returns the Unix timestamp in seconds of 00:00 Europe/Kyiv on the given date. Supported from 1970-01-01.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The date is before 1970-01-01.</exception>
        public static long StartOfDayUnixSeconds(DateOnly date)
        {
            if (date < UnixEpochDate)
            {
                throw new ArgumentOutOfRangeException(nameof(date), date, "Dates before 1970-01-01 are not supported.");
            }

            DateTime midnight = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
            TimeSpan offset = Zone.GetUtcOffset(midnight);
            return new DateTimeOffset(midnight, offset).ToUnixTimeSeconds();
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
