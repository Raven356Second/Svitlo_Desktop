using Svitlo_Core.Helpers;
using Svitlo_Core.Schedule;
using Svitlo_Desktop.Tests.Core.TestData;

namespace Svitlo_Desktop.Tests.Core
{
    /// <summary>
    /// Tests against the real sample captured from the site in PT-1 (Fixtures/schedule-fact.json).
    /// </summary>
    public class ScheduleParserFixtureTests
    {
        private static ParsedSchedule ParseFixture()
        {
            string json = File.ReadAllText(ScheduleJson.FixturePath);
            return ScheduleParser.Parse(json);
        }

        [Fact(DisplayName = "Parses all 12 queues of the real sample for 3 December 2026 without errors")]
        public void Parse_Fixture_ReadsAllQueues()
        {
            ParsedSchedule result = ParseFixture();

            Assert.Empty(result.Errors);
            Assert.Equal(QueuesHelper.All.OrderBy(queue => queue), result.Days.Select(day => day.Queue).OrderBy(queue => queue));
            Assert.All(result.Days, day => Assert.Equal(new DateOnly(2026, 12, 3), day.Date));
            Assert.Equal(new DateOnly(2026, 12, 3), result.Today);
            Assert.Equal(new DateTime(2026, 12, 3, 11, 5, 0), result.SiteUpdatedAt);
        }

        [Fact(DisplayName = "Turns queue 1.1 of the real sample into the outage intervals shown on the site")]
        public void Parse_Fixture_Queue11HasExpectedIntervals()
        {
            ParsedSchedule result = ParseFixture();

            DaySchedule day = result.Days.Single(candidate => candidate.Queue == "1.1");
            string[] intervals = day.GetIntervals().Select(interval => interval.ToString()).ToArray();
            Assert.Equal(
                new[] { "01:00–04:30 Definite", "11:00–17:30 Definite", "21:30–24:00 Definite" },
                intervals);
        }

        [Fact(DisplayName = "Turns queue 6.2 of the real sample into the outage intervals shown on the site")]
        public void Parse_Fixture_Queue62HasExpectedIntervals()
        {
            ParsedSchedule result = ParseFixture();

            DaySchedule day = result.Days.Single(candidate => candidate.Queue == "6.2");
            string[] intervals = day.GetIntervals().Select(interval => interval.ToString()).ToArray();
            Assert.Equal(
                new[] { "00:00–01:30 Definite", "07:00–11:30 Definite", "16:30–21:00 Definite" },
                intervals);
        }
    }
}
