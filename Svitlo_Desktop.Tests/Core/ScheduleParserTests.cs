using Svitlo_Core.Exceptions;
using Svitlo_Core.Schedule;
using Svitlo_Desktop.Tests.Core.TestData;

namespace Svitlo_Desktop.Tests.Core
{
    public class ScheduleParserTests
    {
        [Theory(DisplayName = "Maps each slot value in hour 1 to the two half-hour cells from the requirements table")]
        [InlineData("yes", CellState.On, CellState.On)]
        [InlineData("no", CellState.Definite, CellState.Definite)]
        [InlineData("maybe", CellState.Possible, CellState.Possible)]
        [InlineData("first", CellState.Definite, CellState.On)]
        [InlineData("second", CellState.On, CellState.Definite)]
        [InlineData("mfirst", CellState.Possible, CellState.On)]
        [InlineData("msecond", CellState.On, CellState.Possible)]
        public void Parse_SlotValueInFirstHour_MapsToBothHalves(string value, CellState firstHalf, CellState secondHalf)
        {
            string json = ScheduleJson.SingleQueue(ScheduleJson.December3, "GPV1.1", ScheduleJson.Hours(new Dictionary<int, string> { { 1, value } }));

            ParsedSchedule result = ScheduleParser.Parse(json);

            DaySchedule day = Assert.Single(result.Days);
            Assert.Equal(firstHalf, day.Cells[0]);
            Assert.Equal(secondHalf, day.Cells[1]);
            Assert.All(day.Cells.Skip(2), cell => Assert.Equal(CellState.On, cell));
        }

        [Fact(DisplayName = "Maps 'second' in hour 24 to an outage in the last half-hour cell only")]
        public void Parse_SecondInLastHour_SetsLastCell()
        {
            string json = ScheduleJson.SingleQueue(ScheduleJson.December3, "GPV1.1", ScheduleJson.Hours(new Dictionary<int, string> { { 24, "second" } }));

            ParsedSchedule result = ScheduleParser.Parse(json);

            DaySchedule day = Assert.Single(result.Days);
            Assert.Equal(CellState.On, day.Cells[46]);
            Assert.Equal(CellState.Definite, day.Cells[47]);
        }

        [Fact(DisplayName = "Converts the day key timestamp to its calendar date in Europe/Kyiv and reads the queue name")]
        public void Parse_DayKey_UsesKyivDate()
        {
            string json = ScheduleJson.SingleQueue(ScheduleJson.December3, "GPV3.2", ScheduleJson.Hours());

            ParsedSchedule result = ScheduleParser.Parse(json);

            DaySchedule day = Assert.Single(result.Days);
            Assert.Equal(new DateOnly(2026, 12, 3), day.Date);
            Assert.Equal("3.2", day.Queue);
        }

        [Fact(DisplayName = "Produces a separate day for each date in the data, including tomorrow")]
        public void Parse_TwoDayKeys_ProducesBothDates()
        {
            string hours = ScheduleJson.Hours();
            Dictionary<long, IReadOnlyDictionary<string, string>> days = new Dictionary<long, IReadOnlyDictionary<string, string>>
            {
                { ScheduleJson.December3, new Dictionary<string, string> { { "GPV1.1", hours } } },
                { ScheduleJson.December4, new Dictionary<string, string> { { "GPV1.1", hours } } },
            };

            ParsedSchedule result = ScheduleParser.Parse(ScheduleJson.Document(days));

            Assert.Empty(result.Errors);
            Assert.Equal(
                new[] { new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 4) },
                result.Days.Select(day => day.Date).OrderBy(date => date).ToArray());
        }

        [Fact(DisplayName = "Produces 48 wall-clock cells on the 25-hour daylight-saving day")]
        public void Parse_DaylightSavingDay_Produces48Cells()
        {
            string json = ScheduleJson.SingleQueue(ScheduleJson.October25, "GPV1.1", ScheduleJson.Hours(new Dictionary<int, string> { { 3, "no" } }));

            ParsedSchedule result = ScheduleParser.Parse(json);

            DaySchedule day = Assert.Single(result.Days);
            Assert.Equal(new DateOnly(2026, 10, 25), day.Date);
            Assert.Equal(48, day.Cells.Count);
            Assert.Equal(CellState.Definite, day.Cells[4]);
            Assert.Equal(CellState.Definite, day.Cells[5]);
        }

        [Fact(DisplayName = "Reports an unknown slot value with its value and hour, and still parses the other queues")]
        public void Parse_UnknownSlotValue_FailsOnlyThatQueue()
        {
            Dictionary<long, IReadOnlyDictionary<string, string>> days = new Dictionary<long, IReadOnlyDictionary<string, string>>
            {
                {
                    ScheduleJson.December3,
                    new Dictionary<string, string>
                    {
                        { "GPV1.1", ScheduleJson.Hours(new Dictionary<int, string> { { 7, "partial" } }) },
                        { "GPV1.2", ScheduleJson.Hours() },
                    }
                },
            };

            ParsedSchedule result = ScheduleParser.Parse(ScheduleJson.Document(days));

            DayParseError error = Assert.Single(result.Errors);
            Assert.Equal("1.1", error.QueueKey);
            Assert.Equal(new DateOnly(2026, 12, 3), error.Date);
            Assert.Contains("\"partial\"", error.Message);
            Assert.Contains("hour 7", error.Message);
            DaySchedule day = Assert.Single(result.Days);
            Assert.Equal("1.2", day.Queue);
        }

        [Fact(DisplayName = "Fails a queue with missing hours instead of treating them as power on")]
        public void Parse_MissingHours_FailsThatQueue()
        {
            string json = ScheduleJson.SingleQueue(ScheduleJson.December3, "GPV1.1", ScheduleJson.Hours(omitHours: new[] { 3, 17 }));

            ParsedSchedule result = ScheduleParser.Parse(json);

            Assert.Empty(result.Days);
            DayParseError error = Assert.Single(result.Errors);
            Assert.Contains("Missing hours: 3, 17", error.Message);
        }

        [Fact(DisplayName = "Reports a queue key that is not one of the 12 known queues")]
        public void Parse_UnknownQueueKey_ReportsError()
        {
            string json = ScheduleJson.SingleQueue(ScheduleJson.December3, "GPV7.1", ScheduleJson.Hours());

            ParsedSchedule result = ScheduleParser.Parse(json);

            Assert.Empty(result.Days);
            DayParseError error = Assert.Single(result.Errors);
            Assert.Equal("GPV7.1", error.QueueKey);
        }

        [Fact(DisplayName = "Reports a day key that is not a Unix timestamp")]
        public void Parse_InvalidDayKey_ReportsError()
        {
            string json = "{ \"data\": { \"tomorrow\": { \"GPV1.1\": " + ScheduleJson.Hours() + " } } }";

            ParsedSchedule result = ScheduleParser.Parse(json);

            Assert.Empty(result.Days);
            DayParseError error = Assert.Single(result.Errors);
            Assert.Null(error.Date);
            Assert.Contains("tomorrow", error.Message);
        }

        [Fact(DisplayName = "Reads the site's update time as Kyiv wall-clock time")]
        public void Parse_UpdateValue_ReadsTimestamp()
        {
            string json = ScheduleJson.SingleQueue(ScheduleJson.December3, "GPV1.1", ScheduleJson.Hours());

            ParsedSchedule result = ScheduleParser.Parse(json);

            Assert.Equal(new DateTime(2026, 12, 3, 11, 5, 0), result.SiteUpdatedAt);
        }

        [Fact(DisplayName = "Leaves the update time empty when the value is missing")]
        public void Parse_NoUpdateValue_ReturnsNull()
        {
            Dictionary<long, IReadOnlyDictionary<string, string>> days = new Dictionary<long, IReadOnlyDictionary<string, string>>
            {
                { ScheduleJson.December3, new Dictionary<string, string> { { "GPV1.1", ScheduleJson.Hours() } } },
            };

            ParsedSchedule result = ScheduleParser.Parse(ScheduleJson.Document(days, update: null));

            Assert.Null(result.SiteUpdatedAt);
            Assert.Single(result.Days);
        }

        [Fact(DisplayName = "Rejects text that is not JSON")]
        public void Parse_NotJson_Throws()
        {
            Assert.Throws<ScheduleFormatException>(() => ScheduleParser.Parse("<html>Request unsuccessful</html>"));
        }

        [Fact(DisplayName = "Rejects JSON that has no data object")]
        public void Parse_NoDataObject_Throws()
        {
            Assert.Throws<ScheduleFormatException>(() => ScheduleParser.Parse("{ \"update\": \"03.12.2026 11:05\" }"));
        }
    }
}
