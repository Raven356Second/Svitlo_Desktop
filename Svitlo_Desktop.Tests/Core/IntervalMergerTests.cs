using Svitlo_Core.Schedule;
using Svitlo_Desktop.Tests.Core.TestData;

namespace Svitlo_Desktop.Tests.Core
{
    public class IntervalMergerTests
    {
        private static string[] MergeToText(CellState[] cells)
        {
            return IntervalMerger.Merge(cells).Select(interval => interval.ToString()).ToArray();
        }

        [Fact(DisplayName = "Merges a run of definite cells into one interval")]
        public void Merge_SingleRun_ProducesOneInterval()
        {
            CellState[] cells = CellsBuilder.With((4, 8, CellState.Definite));

            Assert.Equal(new[] { "02:00–04:00 Definite" }, MergeToText(cells));
        }

        [Fact(DisplayName = "Splits adjacent cells of different outage kinds into separate intervals")]
        public void Merge_AdjacentDifferentKinds_ProducesTwoIntervals()
        {
            CellState[] cells = CellsBuilder.With((4, 6, CellState.Definite), (6, 8, CellState.Possible));

            Assert.Equal(new[] { "02:00–03:00 Definite", "03:00–04:00 Possible" }, MergeToText(cells));
        }

        [Fact(DisplayName = "Ends an outage in the last hour at 24:00")]
        public void Merge_LastCells_EndsAtMidnight()
        {
            CellState[] cells = CellsBuilder.With((46, 48, CellState.Definite));

            IReadOnlyList<ShutdownInterval> intervals = IntervalMerger.Merge(cells);

            ShutdownInterval interval = Assert.Single(intervals);
            Assert.Equal("23:00–24:00 Definite", interval.ToString());
            Assert.Equal(TimeSpan.FromHours(24), interval.End);
        }

        [Fact(DisplayName = "Produces no intervals when power is on all day")]
        public void Merge_AllOn_ProducesNoIntervals()
        {
            Assert.Empty(IntervalMerger.Merge(CellsBuilder.AllOn()));
        }

        [Fact(DisplayName = "Produces one 00:00–24:00 interval when the whole day is an outage")]
        public void Merge_AllDefinite_ProducesWholeDay()
        {
            CellState[] cells = CellsBuilder.With((0, 48, CellState.Definite));

            Assert.Equal(new[] { "00:00–24:00 Definite" }, MergeToText(cells));
        }

        [Fact(DisplayName = "Keeps outages separated by power-on cells as separate intervals")]
        public void Merge_OutagesWithGap_ProducesTwoIntervals()
        {
            CellState[] cells = CellsBuilder.With((2, 4, CellState.Definite), (6, 8, CellState.Definite));

            Assert.Equal(new[] { "01:00–02:00 Definite", "03:00–04:00 Definite" }, MergeToText(cells));
        }

        [Fact(DisplayName = "Rejects a day that does not have exactly 48 cells")]
        public void Merge_WrongCellCount_Throws()
        {
            Assert.Throws<ArgumentException>(() => IntervalMerger.Merge(new CellState[24]));
        }

        [Fact(DisplayName = "Expands merged intervals back into the same 48 cells")]
        public void ToCells_MergedIntervals_RoundTrips()
        {
            CellState[] cells = CellsBuilder.With((0, 3, CellState.Definite), (3, 5, CellState.Possible), (40, 48, CellState.Definite));

            IReadOnlyList<CellState> roundTripped = IntervalMerger.ToCells(IntervalMerger.Merge(cells));

            Assert.Equal(cells, roundTripped);
        }

        [Fact(DisplayName = "Rejects overlapping intervals when expanding them into cells")]
        public void ToCells_OverlappingIntervals_Throws()
        {
            ShutdownInterval[] intervals =
            {
                new ShutdownInterval(2, 6, CellState.Definite),
                new ShutdownInterval(5, 8, CellState.Possible),
            };

            Assert.Throws<ArgumentException>(() => IntervalMerger.ToCells(intervals));
        }
    }
}
