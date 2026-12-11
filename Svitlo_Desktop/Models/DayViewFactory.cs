using Svitlo_Core.Helpers;
using Svitlo_Core.Schedule;

namespace Svitlo_Desktop.Models
{
    /// <summary>
    /// Builds the timeline and the text list from cell states, using the merge and diff in <c>Svitlo_Core</c>.
    /// </summary>
    public static class DayViewFactory
    {
        /// <summary>
        /// Shows <paramref name="current"/>; when <paramref name="previous"/> is given, marks every cell with its change
        /// against it (FR-14) and lists the changed ranges after the intervals.
        /// </summary>
        public static DayView Create(IReadOnlyList<CellState> current, IReadOnlyList<CellState>? previous)
        {
            IReadOnlyList<CellDiff> diffs = ScheduleDiffer.Compare(previous, current);
            List<TimelineCell> cells = new List<TimelineCell>(diffs.Count);
            foreach (CellDiff diff in diffs)
            {
                cells.Add(new TimelineCell(diff.Cell, diff.Current, diff.Change, Describe(diff)));
            }

            List<string> lines = IntervalMerger.Merge(current).Select(interval => interval.ToString()).ToList();
            if (lines.Count == 0)
            {
                lines.Add("No outages");
            }

            if (previous != null)
            {
                lines.AddRange(ScheduleDiffer.Summarize(diffs).Select(range => range.ToString()));
            }

            return new DayView(cells, lines, previous != null);
        }

        private static string Describe(CellDiff diff)
        {
            string text = DayGridHelper.FormatInterval(diff.Cell, diff.Cell + 1, diff.Current.ToString());
            switch (diff.Change)
            {
                case CellChange.Added:
                    return text + " · Added (was On)";
                case CellChange.Removed:
                    return text + " · Removed (was " + diff.Previous + ")";
                case CellChange.KindChanged:
                    return text + " · Kind changed (was " + diff.Previous + ")";
                default:
                    return text;
            }
        }
    }
}
