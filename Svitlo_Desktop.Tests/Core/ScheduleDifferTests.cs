using Svitlo_Core.Schedule;
using Svitlo_Desktop.Tests.Core.TestData;

namespace Svitlo_Desktop.Tests.Core
{
    public class ScheduleDifferTests
    {
        private static CellChange[] ChangesFor(IReadOnlyList<CellDiff> diffs, int start, int end)
        {
            return diffs.Skip(start).Take(end - start).Select(diff => diff.Change).Distinct().ToArray();
        }

        [Fact(DisplayName = "Marks an outage that was extended later in the day as added only for the new time")]
        public void Compare_ExtendedOutage_MarksNewCellsAdded()
        {
            CellState[] previous = CellsBuilder.With((20, 24, CellState.Definite));
            CellState[] current = CellsBuilder.With((20, 28, CellState.Definite));

            IReadOnlyList<CellDiff> diffs = ScheduleDiffer.Compare(previous, current);

            Assert.Equal(new[] { CellChange.Unchanged }, ChangesFor(diffs, 20, 24));
            Assert.Equal(new[] { CellChange.Added }, ChangesFor(diffs, 24, 28));
            Assert.Equal(new[] { "Added 12:00–14:00" }, ScheduleDiffer.Summarize(diffs).Select(range => range.ToString()));
        }

        [Fact(DisplayName = "Marks a cancelled outage as removed")]
        public void Compare_CancelledOutage_MarksCellsRemoved()
        {
            CellState[] previous = CellsBuilder.With((20, 24, CellState.Definite));
            CellState[] current = CellsBuilder.AllOn();

            IReadOnlyList<CellDiff> diffs = ScheduleDiffer.Compare(previous, current);

            Assert.Equal(new[] { CellChange.Removed }, ChangesFor(diffs, 20, 24));
            Assert.Equal(new[] { "Removed 10:00–12:00" }, ScheduleDiffer.Summarize(diffs).Select(range => range.ToString()));
        }

        [Fact(DisplayName = "Treats a new possible outage as added and a dropped possible outage as removed")]
        public void Compare_PossibleOutages_AreAddedAndRemoved()
        {
            CellState[] withPossible = CellsBuilder.With((24, 26, CellState.Possible));
            CellState[] allOn = CellsBuilder.AllOn();

            IReadOnlyList<CellDiff> added = ScheduleDiffer.Compare(allOn, withPossible);
            IReadOnlyList<CellDiff> removed = ScheduleDiffer.Compare(withPossible, allOn);

            Assert.Equal(new[] { CellChange.Added }, ChangesFor(added, 24, 26));
            Assert.Equal(new[] { CellChange.Removed }, ChangesFor(removed, 24, 26));
        }

        [Fact(DisplayName = "Marks a switch from definite to possible as a kind change, neither added nor removed")]
        public void Compare_DefiniteToPossible_MarksKindChanged()
        {
            CellState[] previous = CellsBuilder.With((24, 26, CellState.Definite));
            CellState[] current = CellsBuilder.With((24, 26, CellState.Possible));

            IReadOnlyList<CellDiff> diffs = ScheduleDiffer.Compare(previous, current);

            Assert.Equal(new[] { CellChange.KindChanged }, ChangesFor(diffs, 24, 26));
            Assert.Equal(
                new[] { "Kind changed 12:00–13:00 Definite→Possible" },
                ScheduleDiffer.Summarize(diffs).Select(range => range.ToString()));
        }

        [Fact(DisplayName = "Marks nothing when both versions are identical")]
        public void Compare_IdenticalVersions_AllUnchanged()
        {
            CellState[] cells = CellsBuilder.With((10, 20, CellState.Definite), (30, 32, CellState.Possible));

            IReadOnlyList<CellDiff> diffs = ScheduleDiffer.Compare(cells, cells);

            Assert.All(diffs, diff => Assert.Equal(CellChange.Unchanged, diff.Change));
            Assert.Empty(ScheduleDiffer.Summarize(diffs));
        }

        [Fact(DisplayName = "Marks nothing for the first recorded version, which has no earlier version")]
        public void Compare_FirstVersion_AllUnchanged()
        {
            CellState[] cells = CellsBuilder.With((10, 20, CellState.Definite));

            IReadOnlyList<CellDiff> diffs = ScheduleDiffer.Compare(null, cells);

            Assert.All(diffs, diff => Assert.Equal(CellChange.Unchanged, diff.Change));
            Assert.All(diffs, diff => Assert.Null(diff.Previous));
            Assert.Equal(CellState.Definite, diffs[10].Current);
            Assert.Empty(ScheduleDiffer.Summarize(diffs));
        }

        [Fact(DisplayName = "Compares the first and latest version of the day, ignoring an outage added and removed in between")]
        public void Compare_WholeDay_UsesOnlyFirstAndLatest()
        {
            CellState[] first = CellsBuilder.With((20, 24, CellState.Definite));
            CellState[] latest = CellsBuilder.With((24, 28, CellState.Definite));

            IReadOnlyList<CellDiff> diffs = ScheduleDiffer.Compare(first, latest);

            Assert.Equal(new[] { CellChange.Removed }, ChangesFor(diffs, 20, 24));
            Assert.Equal(new[] { CellChange.Added }, ChangesFor(diffs, 24, 28));
            Assert.Equal(
                new[] { "Removed 10:00–12:00", "Added 12:00–14:00" },
                ScheduleDiffer.Summarize(diffs).Select(range => range.ToString()));
        }

        [Fact(DisplayName = "Splits a changed run into separate ranges where the new outage kind changes")]
        public void Summarize_AddedRunWithTwoKinds_SplitsRanges()
        {
            CellState[] previous = CellsBuilder.AllOn();
            CellState[] current = CellsBuilder.With((0, 2, CellState.Definite), (2, 4, CellState.Possible));

            IReadOnlyList<ChangeRange> ranges = ScheduleDiffer.Summarize(ScheduleDiffer.Compare(previous, current));

            Assert.Equal(2, ranges.Count);
            Assert.Equal(new ChangeRange(CellChange.Added, 0, 2, CellState.On, CellState.Definite), ranges[0]);
            Assert.Equal(new ChangeRange(CellChange.Added, 2, 4, CellState.On, CellState.Possible), ranges[1]);
        }
    }
}
