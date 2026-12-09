using Svitlo_Core.Schedule;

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
            Assert.Equal(expected, DayGrid.FormatBoundary(boundary));
        }

        [Fact(DisplayName = "Uses the Kyiv date for a fetch shortly after Kyiv midnight, while UTC is still on the previous day")]
        public void Today_AfterKyivMidnight_ReturnsKyivDate()
        {
            DateTimeOffset utc = new DateTimeOffset(2026, 12, 2, 22, 30, 0, TimeSpan.Zero);

            Assert.Equal(new DateOnly(2026, 12, 3), KyivTime.Today(utc));
        }

        [Theory(DisplayName = "Converts site queue keys to queue names and rejects unknown ones")]
        [InlineData("GPV1.1", "1.1")]
        [InlineData("GPV6.2", "6.2")]
        [InlineData("GPV7.1", null)]
        [InlineData("1.1", null)]
        public void FromSiteKey_ReturnsQueueOrNull(string siteKey, string? expected)
        {
            Assert.Equal(expected, Queues.FromSiteKey(siteKey));
        }

        [Fact(DisplayName = "Lists exactly the 12 queues in display order")]
        public void All_ListsTwelveQueuesInOrder()
        {
            Assert.Equal(
                new[] { "1.1", "1.2", "2.1", "2.2", "3.1", "3.2", "4.1", "4.2", "5.1", "5.2", "6.1", "6.2" },
                Queues.All);
        }
    }
}
