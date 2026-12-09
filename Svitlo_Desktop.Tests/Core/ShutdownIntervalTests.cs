using Svitlo_Core.Schedule;

namespace Svitlo_Desktop.Tests.Core
{
    public class ShutdownIntervalTests
    {
        [Theory(DisplayName = "Rejects intervals whose start or end lies outside the day or that are empty")]
        [InlineData(-1, 2)]
        [InlineData(48, 49)]
        [InlineData(5, 5)]
        [InlineData(6, 5)]
        [InlineData(0, 49)]
        public void Constructor_InvalidCells_Throws(int startCell, int endCell)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new ShutdownInterval(startCell, endCell, CellState.Definite));
        }

        [Fact(DisplayName = "Rejects an interval of the power-on state")]
        public void Constructor_OnKind_Throws()
        {
            Assert.Throws<ArgumentException>(() => new ShutdownInterval(0, 2, CellState.On));
        }

        [Fact(DisplayName = "Rejects an interval with an undefined kind value")]
        public void Constructor_UndefinedKind_Throws()
        {
            Assert.Throws<ArgumentException>(() => new ShutdownInterval(0, 2, (CellState)7));
        }

        [Fact(DisplayName = "Exposes start and end as offsets from midnight")]
        public void StartAndEnd_ReturnTimeOfDay()
        {
            ShutdownInterval interval = new ShutdownInterval(16, 23, CellState.Definite);

            Assert.Equal(new TimeSpan(8, 0, 0), interval.Start);
            Assert.Equal(new TimeSpan(11, 30, 0), interval.End);
            Assert.Equal("08:00–11:30 Definite", interval.ToString());
        }
    }
}
