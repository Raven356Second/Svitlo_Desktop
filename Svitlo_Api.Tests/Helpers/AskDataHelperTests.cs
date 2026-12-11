using Svitlo_Api.Dto;
using Svitlo_Api.Helpers;
using Svitlo_Contracts.Ask;
using Svitlo_Contracts.Schedules;

namespace Svitlo_Api.Tests.Helpers
{
    public class AskDataHelperTests
    {
        private static readonly DateOnly Date = new DateOnly(2026, 12, 12);

        [Fact(DisplayName = "Writes one line per version with its number, Kyiv record time and intervals")]
        public void FormatDays_Versions_WritesOneLineEach()
        {
            VersionDto first = Version(1, new DateTimeOffset(2026, 12, 12, 6, 5, 0, TimeSpan.Zero), new IntervalDto(16, 23, IntervalKind.Definite), new IntervalDto(36, 38, IntervalKind.Possible));
            VersionDto second = Version(2, new DateTimeOffset(2026, 12, 12, 12, 30, 0, TimeSpan.Zero));

            string text = AskDataHelper.FormatDays(new[] { new AskDayData(Date, new[] { first, second }) });

            Assert.Equal(
                "2026-12-12 v1 (recorded 08:05): 08:00–11:30 Definite; 18:00–19:00 Possible\n"
                + "2026-12-12 v2 (recorded 14:30): no outages\n",
                text);
        }

        [Fact(DisplayName = "Says no stored schedule for a date without versions")]
        public void FormatDays_NoVersions_SaysNoStoredSchedule()
        {
            string text = AskDataHelper.FormatDays(new[] { new AskDayData(Date, Array.Empty<VersionDto>()) });

            Assert.Equal("2026-12-12: no stored schedule\n", text);
        }

        [Fact(DisplayName = "Describes the query in one line with its window as times")]
        public void FormatQuery_WritesOneLine()
        {
            AskQueryDto query = new AskQueryDto("3.1", new[] { Date, Date.AddDays(1) }, 36, 48, AskOutageKind.Any, AskTopic.Outages, "uk");

            Assert.Equal("queue 3.1; dates 2026-12-12, 2026-12-13; window 18:00–24:00; kind Any; topic Outages", AskDataHelper.FormatQuery(query));
        }

        private static VersionDto Version(int number, DateTimeOffset recordedAtUtc, params IntervalDto[] intervals)
        {
            return new VersionDto("3.1", Date, number, recordedAtUtc, recordedAtUtc, null, intervals);
        }
    }
}
