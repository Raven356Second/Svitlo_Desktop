using Svitlo_Core.Helpers;

namespace Svitlo_Core.Schedule
{
    /// <summary>
    /// Converts between the 48 cells of a day and its outage intervals (docs/requirements.md, FR-8).
    /// </summary>
    public static class IntervalMerger
    {
        /// <summary>
        /// Merges each run of adjacent cells with the same outage kind into one interval. On cells produce no interval.
        /// </summary>
        public static IReadOnlyList<ShutdownInterval> Merge(IReadOnlyList<CellState> cells)
        {
            DayGridHelper.EnsureFullDay(cells, nameof(cells));

            List<ShutdownInterval> intervals = new List<ShutdownInterval>();
            int start = 0;
            while (start < cells.Count)
            {
                CellState state = cells[start];
                if (state == CellState.On)
                {
                    start++;
                    continue;
                }

                int end = start + 1;
                while (end < cells.Count && cells[end] == state)
                {
                    end++;
                }

                intervals.Add(new ShutdownInterval(start, end, state));
                start = end;
            }

            return intervals;
        }

        /// <summary>
        /// Expands intervals back into the 48 cells of a day. Cells not covered by any interval are On.
        /// </summary>
        /// <exception cref="ArgumentException">Two intervals overlap.</exception>
        public static IReadOnlyList<CellState> ToCells(IEnumerable<ShutdownInterval> intervals)
        {
            ArgumentNullException.ThrowIfNull(intervals);

            CellState[] cells = new CellState[DayGridHelper.CellsPerDay];
            foreach (ShutdownInterval interval in intervals)
            {
                for (int cell = interval.StartCell; cell < interval.EndCell; cell++)
                {
                    if (cells[cell] != CellState.On)
                    {
                        throw new ArgumentException("The intervals overlap at " + DayGridHelper.FormatBoundary(cell) + ".", nameof(intervals));
                    }

                    cells[cell] = interval.Kind;
                }
            }

            return Array.AsReadOnly(cells);
        }
    }
}
