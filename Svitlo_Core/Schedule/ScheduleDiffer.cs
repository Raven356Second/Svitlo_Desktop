using Svitlo_Core.Helpers;

namespace Svitlo_Core.Schedule
{
    /// <summary>
    /// Compares two versions of a schedule day cell by cell (docs/requirements.md, FR-14 and FR-15).
    /// For the diff against the previous version pass the two consecutive versions; for the whole-day diff
    /// pass the first and the latest version of the date.
    /// </summary>
    public static class ScheduleDiffer
    {
        /// <summary>
        /// Compares the cells of the version being shown with the cells of an earlier version.
        /// When <paramref name="previous"/> is null (the first recorded version), every cell is Unchanged.
        /// </summary>
        public static IReadOnlyList<CellDiff> Compare(IReadOnlyList<CellState>? previous, IReadOnlyList<CellState> current)
        {
            DayGridHelper.EnsureFullDay(current, nameof(current));
            if (previous != null)
            {
                DayGridHelper.EnsureFullDay(previous, nameof(previous));
            }

            List<CellDiff> diffs = new List<CellDiff>(DayGridHelper.CellsPerDay);
            for (int cell = 0; cell < DayGridHelper.CellsPerDay; cell++)
            {
                CellState? before = previous?[cell];
                CellState now = current[cell];
                diffs.Add(new CellDiff(cell, before, now, Classify(before, now)));
            }

            return diffs;
        }

        /// <summary>
        /// Groups adjacent changed cells into ranges for the text list. Unchanged cells are left out.
        /// </summary>
        public static IReadOnlyList<ChangeRange> Summarize(IReadOnlyList<CellDiff> diffs)
        {
            ArgumentNullException.ThrowIfNull(diffs);

            List<ChangeRange> ranges = new List<ChangeRange>();
            int start = 0;
            while (start < diffs.Count)
            {
                CellDiff first = diffs[start];
                if (first.Change == CellChange.Unchanged || first.Previous == null)
                {
                    start++;
                    continue;
                }

                int end = start + 1;
                while (end < diffs.Count && IsSameRun(first, diffs[end - 1], diffs[end]))
                {
                    end++;
                }

                ranges.Add(new ChangeRange(first.Change, first.Cell, diffs[end - 1].Cell + 1, first.Previous.Value, first.Current));
                start = end;
            }

            return ranges;
        }

        private static CellChange Classify(CellState? previous, CellState current)
        {
            if (previous == null || previous.Value == current)
            {
                return CellChange.Unchanged;
            }

            if (previous.Value == CellState.On)
            {
                return CellChange.Added;
            }

            if (current == CellState.On)
            {
                return CellChange.Removed;
            }

            return CellChange.KindChanged;
        }

        private static bool IsSameRun(CellDiff first, CellDiff last, CellDiff next)
        {
            return next.Cell == last.Cell + 1
                && next.Change == first.Change
                && next.Previous == first.Previous
                && next.Current == first.Current;
        }
    }
}
