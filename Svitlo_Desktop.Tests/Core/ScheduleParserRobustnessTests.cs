using Svitlo_Core.Schedule;
using Svitlo_Desktop.Tests.Core.TestData;

namespace Svitlo_Desktop.Tests.Core
{
    /// <summary>
    /// Malformed or hostile input, as the API may receive it from clients. The parser must report these
    /// as errors and never throw anything other than <see cref="Svitlo_Core.Exceptions.ScheduleFormatException"/>.
    /// </summary>
    public class ScheduleParserRobustnessTests
    {
        private static readonly string ValidHours = ScheduleJson.Hours();

        private static DayParseError ParseSingleError(string json)
        {
            ParsedSchedule result = ScheduleParser.Parse(json);
            Assert.Empty(result.Days);
            return Assert.Single(result.Errors);
        }

        [Theory(DisplayName = "Reports a day key outside the supported date range as an error instead of throwing")]
        [InlineData("99999999999999")]
        [InlineData("9223372036854775807")]
        public void Parse_DayKeyOutOfRange_ReportsError(string dayKey)
        {
            DayParseError error = ParseSingleError("{ \"data\": { \"" + dayKey + "\": { \"GPV1.1\": " + ValidHours + " } } }");

            Assert.Null(error.Date);
            Assert.Contains("out of range", error.Message);
        }

        [Fact(DisplayName = "Reports a day key that is not midnight in Kyiv")]
        public void Parse_DayKeyNotMidnight_ReportsError()
        {
            DayParseError error = ParseSingleError(ScheduleJson.SingleQueue(ScheduleJson.December3 + 1, "GPV1.1", ValidHours));

            Assert.Contains("not 00:00", error.Message);
        }

        [Fact(DisplayName = "Reports a day key written with a leading zero")]
        public void Parse_DayKeyWithLeadingZero_ReportsError()
        {
            DayParseError error = ParseSingleError("{ \"data\": { \"0" + ScheduleJson.December3 + "\": { \"GPV1.1\": " + ValidHours + " } } }");

            Assert.Contains("is not a Unix timestamp", error.Message);
        }

        [Fact(DisplayName = "Drops a queue and date that appears twice and reports it, keeping the other queues")]
        public void Parse_SameDayKeyTwice_DropsDuplicateQueue()
        {
            string day = "\"" + ScheduleJson.December3 + "\"";
            string json = "{ \"data\": { "
                + day + ": { \"GPV1.1\": " + ValidHours + " }, "
                + day + ": { \"GPV1.1\": " + ScheduleJson.Hours(new Dictionary<int, string> { { 5, "no" } }) + ", \"GPV1.2\": " + ValidHours + " } } }";

            ParsedSchedule result = ScheduleParser.Parse(json);

            DaySchedule kept = Assert.Single(result.Days);
            Assert.Equal("1.2", kept.Queue);
            DayParseError error = Assert.Single(result.Errors);
            Assert.Equal("1.1", error.QueueKey);
            Assert.Contains("2 entries", error.Message);
        }

        [Fact(DisplayName = "Drops a queue that appears twice within one day and reports it")]
        public void Parse_SameQueueTwiceInDay_DropsQueue()
        {
            string json = "{ \"data\": { \"" + ScheduleJson.December3 + "\": { \"GPV1.1\": " + ValidHours + ", \"GPV1.1\": " + ValidHours + " } } }";

            DayParseError error = ParseSingleError(json);

            Assert.Equal("1.1", error.QueueKey);
            Assert.Equal(new DateOnly(2026, 12, 3), error.Date);
        }

        [Fact(DisplayName = "Drops the valid copy of a duplicated queue too when the other copy is malformed, and reports the duplicate")]
        public void Parse_DuplicateQueueWithOneMalformedCopy_DropsBoth()
        {
            string malformed = ScheduleJson.Hours(new Dictionary<int, string> { { 3, "partial" } });
            string json = "{ \"data\": { \"" + ScheduleJson.December3 + "\": { \"GPV1.1\": " + malformed + ", \"GPV1.1\": " + ValidHours + " } } }";

            ParsedSchedule result = ScheduleParser.Parse(json);

            Assert.Empty(result.Days);
            Assert.Equal(2, result.Errors.Count);
            Assert.Contains(result.Errors, error => error.Message.Contains("\"partial\""));
            Assert.Contains(result.Errors, error => error.QueueKey == "1.1" && error.Message.Contains("2 entries"));
        }

        [Fact(DisplayName = "Reports a day whose value is not an object")]
        public void Parse_DayNotObject_ReportsError()
        {
            DayParseError error = ParseSingleError("{ \"data\": { \"" + ScheduleJson.December3 + "\": 5 } }");

            Assert.Equal(new DateOnly(2026, 12, 3), error.Date);
            Assert.Contains("not an object", error.Message);
        }

        [Fact(DisplayName = "Reports a queue whose hours are not an object")]
        public void Parse_HoursNotObject_ReportsError()
        {
            DayParseError error = ParseSingleError(ScheduleJson.SingleQueue(ScheduleJson.December3, "GPV1.1", "\"yes\""));

            Assert.Equal("1.1", error.QueueKey);
            Assert.Contains("not an object", error.Message);
        }

        [Theory(DisplayName = "Reports hour keys outside 1 to 24 or written with a leading zero")]
        [InlineData("0")]
        [InlineData("25")]
        [InlineData("01")]
        [InlineData("x")]
        public void Parse_InvalidHourKey_ReportsError(string hourKey)
        {
            string hours = ValidHours.Replace("\"1\": \"yes\"", "\"" + hourKey + "\": \"yes\"");

            DayParseError error = ParseSingleError(ScheduleJson.SingleQueue(ScheduleJson.December3, "GPV1.1", hours));

            Assert.Contains("Unknown hour key \"" + hourKey + "\"", error.Message);
        }

        [Fact(DisplayName = "Reports an hour that appears twice instead of letting the last value win")]
        public void Parse_DuplicateHour_ReportsError()
        {
            string hours = ValidHours.Replace("\"1\": \"yes\"", "\"1\": \"yes\", \"1\": \"no\"");

            DayParseError error = ParseSingleError(ScheduleJson.SingleQueue(ScheduleJson.December3, "GPV1.1", hours));

            Assert.Contains("Hour 1 appears more than once", error.Message);
        }

        [Fact(DisplayName = "Reports a slot value that is not a string")]
        public void Parse_NonStringSlotValue_ReportsError()
        {
            string hours = ValidHours.Replace("\"2\": \"yes\"", "\"2\": 1");

            DayParseError error = ParseSingleError(ScheduleJson.SingleQueue(ScheduleJson.December3, "GPV1.1", hours));

            Assert.Contains("hour 2", error.Message);
        }

        [Theory(DisplayName = "Leaves 'today' empty when it is missing, not a number or out of range")]
        [InlineData(null)]
        [InlineData("\"x\"")]
        [InlineData("99999999999999")]
        [InlineData("1.5")]
        public void Parse_InvalidToday_ReturnsNull(string? todayJson)
        {
            string today = todayJson == null ? string.Empty : ", \"today\": " + todayJson;
            string json = "{ \"data\": { \"" + ScheduleJson.December3 + "\": { \"GPV1.1\": " + ValidHours + " } }" + today + " }";

            ParsedSchedule result = ScheduleParser.Parse(json);

            Assert.Null(result.Today);
            Assert.Single(result.Days);
        }
    }
}
