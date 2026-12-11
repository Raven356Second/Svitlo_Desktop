using Svitlo_Contracts.Ask;
using Svitlo_Desktop.Helpers;

namespace Svitlo_Desktop.Tests.Helpers
{
    public class DisplayFormatHelperAskTests
    {
        [Fact(DisplayName = "Describes a whole-day question about one date and queue")]
        public void AskQuery_WholeDay_SaysWholeDay()
        {
            AskQueryDto query = new AskQueryDto("1.1", new[] { new DateOnly(2026, 12, 3) }, 0, 48, AskOutageKind.Any, AskTopic.Power, "en");

            Assert.Equal("Queue 1.1 · 03.12 · whole day · power", DisplayFormatHelper.AskQuery(query));
        }

        [Fact(DisplayName = "Lists every date and names a kind filter and the changes topic")]
        public void AskQuery_DatesKindAndTopic_AreListed()
        {
            AskQueryDto query = new AskQueryDto(
                "6.2", new[] { new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 4) }, 12, 25, AskOutageKind.Possible, AskTopic.Changes, "uk");

            Assert.Equal("Queue 6.2 · 03.12, 04.12 · 06:00–12:30 · possible outages only · changes", DisplayFormatHelper.AskQuery(query));
        }
    }
}
