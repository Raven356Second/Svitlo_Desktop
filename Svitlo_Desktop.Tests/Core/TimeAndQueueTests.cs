using Svitlo_Core.Helpers;

namespace Svitlo_Desktop.Tests.Core
{
    public class TimeAndQueueTests
    {
        [Theory(DisplayName = "Formats cell boundaries as wall-clock times, with the end of the day as 24:00")]
        [InlineData(0, "00:00")]
        [InlineData(1, "00:30")]
        [InlineData(23, "11:30")]
        [InlineData(48, "24:00")]
        public void FormatBoundary_ReturnsWallClockTime(int boundary, string expected)
        {
            Assert.Equal(expected, DayGridHelper.FormatBoundary(boundary));
        }

        [Theory(DisplayName = "Rejects cell boundaries outside 0 to 48")]
        [InlineData(-1)]
        [InlineData(49)]
        public void Boundary_OutOfRange_Throws(int boundary)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => DayGridHelper.FormatBoundary(boundary));
            Assert.Throws<ArgumentOutOfRangeException>(() => DayGridHelper.ToTimeOfDay(boundary));
        }

        [Theory(DisplayName = "Returns the Unix timestamp of Kyiv midnight in winter and summer time")]
        [InlineData(2026, 12, 3, 1796248800)]
        [InlineData(2026, 10, 25, 1792875600)]
        public void StartOfDayUnixSeconds_ReturnsKyivMidnight(int year, int month, int day, long expected)
        {
            Assert.Equal(expected, KyivTimeHelper.StartOfDayUnixSeconds(new DateOnly(year, month, day)));
        }

        [Fact(DisplayName = "Rejects dates before 1970 when computing the Kyiv midnight timestamp")]
        public void StartOfDayUnixSeconds_BeforeEpoch_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => KyivTimeHelper.StartOfDayUnixSeconds(new DateOnly(1969, 12, 31)));
        }

        [Fact(DisplayName = "Converts an instant to Kyiv wall-clock time, in winter (UTC+2) and in summer (UTC+3)")]
        public void WallClock_WinterAndSummer_ReturnsKyivTime()
        {
            DateTime winter = KyivTimeHelper.WallClock(new DateTimeOffset(2026, 12, 2, 22, 30, 0, TimeSpan.Zero));
            DateTime summer = KyivTimeHelper.WallClock(new DateTimeOffset(2026, 7, 1, 9, 0, 0, TimeSpan.Zero));

            Assert.Equal(new DateTime(2026, 12, 3, 0, 30, 0), winter);
            Assert.Equal(new DateTime(2026, 7, 1, 12, 0, 0), summer);
            Assert.Equal(DateTimeKind.Unspecified, winter.Kind);
        }

        [Fact(DisplayName = "Uses the Kyiv date for a fetch shortly after Kyiv midnight, while UTC is still on the previous day")]
        public void Today_AfterKyivMidnight_ReturnsKyivDate()
        {
            DateTimeOffset utc = new DateTimeOffset(2026, 12, 2, 22, 30, 0, TimeSpan.Zero);

            Assert.Equal(new DateOnly(2026, 12, 3), KyivTimeHelper.Today(utc));
        }

        [Theory(DisplayName = "Converts site queue keys to queue names and rejects unknown ones")]
        [InlineData("GPV1.1", "1.1")]
        [InlineData("GPV6.2", "6.2")]
        [InlineData("GPV7.1", null)]
        [InlineData("1.1", null)]
        public void FromSiteKey_ReturnsQueueOrNull(string siteKey, string? expected)
        {
            Assert.Equal(expected, QueuesHelper.FromSiteKey(siteKey));
        }

        [Fact(DisplayName = "Lists exactly the 12 queues in display order")]
        public void All_ListsTwelveQueuesInOrder()
        {
            Assert.Equal(
                new[] { "1.1", "1.2", "2.1", "2.2", "3.1", "3.2", "4.1", "4.2", "5.1", "5.2", "6.1", "6.2" },
                QueuesHelper.All);
        }
    }
}
