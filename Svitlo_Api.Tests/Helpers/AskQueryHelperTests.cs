using Svitlo_Api.Dto;
using Svitlo_Api.Helpers;
using Svitlo_Contracts.Ask;

namespace Svitlo_Api.Tests.Helpers
{
    public class AskQueryHelperTests
    {
        private static readonly DateOnly Today = new DateOnly(2026, 12, 11);

        [Fact(DisplayName = "Keeps a valid queue, dates, window, kind, topic and language as Claude returned them")]
        public void Check_ValidDraft_KeepsValues()
        {
            AskQueryDraft draft = new AskQueryDraft("3.1", new[] { "2026-12-13", "2026-12-12" }, "18:00", "24:00", "definite", "power", "en");

            AskQueryDto query = AskQueryHelper.Check(draft, "1.1", Today);

            Assert.Equal("3.1", query.Queue);
            Assert.Equal(new[] { new DateOnly(2026, 12, 12), new DateOnly(2026, 12, 13) }, query.Dates);
            Assert.Equal(36, query.FromCell);
            Assert.Equal(48, query.ToCell);
            Assert.Equal(AskOutageKind.Definite, query.Kind);
            Assert.Equal(AskTopic.Power, query.Topic);
            Assert.Equal("en", query.Language);
        }

        [Fact(DisplayName = "Replaces an unknown queue, missing dates and unknown words with the selected queue, today and the defaults")]
        public void Check_InvalidDraft_UsesDefaults()
        {
            AskQueryDraft draft = new AskQueryDraft("7.1", null, null, null, "sometimes", "weather", "de");

            AskQueryDto query = AskQueryHelper.Check(draft, "1.2", Today);

            Assert.Equal("1.2", query.Queue);
            Assert.Equal(new[] { Today }, query.Dates);
            Assert.Equal(0, query.FromCell);
            Assert.Equal(48, query.ToCell);
            Assert.Equal(AskOutageKind.Any, query.Kind);
            Assert.Equal(AskTopic.Outages, query.Topic);
            Assert.Equal("uk", query.Language);
        }

        [Fact(DisplayName = "Drops invalid and repeated dates and keeps at most seven")]
        public void Check_ManyDates_KeepsSevenValidOnes()
        {
            string[] dates = new[] { "2026-12-01", "2026-12-01", "12/02/2026", "2026-13-01", "2026-12-02", "2026-12-03", "2026-12-04", "2026-12-05", "2026-12-06", "2026-12-07", "2026-12-08" };

            AskQueryDto query = AskQueryHelper.Check(new AskQueryDraft("1.1", dates, "", "", "any", "outages", "uk"), "1.1", Today);

            Assert.Equal(AskQueryHelper.MaxDates, query.Dates.Count);
            Assert.Equal(new DateOnly(2026, 12, 1), query.Dates[0]);
            Assert.Equal(new DateOnly(2026, 12, 7), query.Dates[^1]);
        }

        [Theory(DisplayName = "Rounds the window start down and its end up to the half hour")]
        [InlineData("07:45", "09:10", 15, 19)]
        [InlineData("00:00", "00:30", 0, 1)]
        [InlineData("23:59", "24:00", 47, 48)]
        public void Check_Window_RoundsToCells(string from, string to, int fromCell, int toCell)
        {
            AskQueryDto query = AskQueryHelper.Check(new AskQueryDraft("1.1", null, from, to, "any", "outages", "uk"), "1.1", Today);

            Assert.Equal(fromCell, query.FromCell);
            Assert.Equal(toCell, query.ToCell);
        }

        [Theory(DisplayName = "Uses the whole day for a reversed, empty, malformed or out-of-range window")]
        [InlineData("18:00", "12:00")]
        [InlineData("10:00", "10:00")]
        [InlineData("", "")]
        [InlineData("6pm", "9pm")]
        [InlineData("25:00", "26:00")]
        [InlineData("10:60", "11:00")]
        [InlineData("-1:00", "02:00")]
        [InlineData("10:00", "24:30")]
        public void Check_BadWindow_UsesWholeDay(string from, string to)
        {
            AskQueryDto query = AskQueryHelper.Check(new AskQueryDraft("1.1", null, from, to, "any", "outages", "uk"), "1.1", Today);

            Assert.Equal(0, query.FromCell);
            Assert.Equal(48, query.ToCell);
        }
    }
}
