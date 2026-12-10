using Svitlo_Core.Helpers;

namespace Svitlo_Core.Schedule
{
    /// <summary>
    /// The schedule of one queue on one date: 48 half-hour cells in Europe/Kyiv wall-clock time.
    /// </summary>
    public sealed class DaySchedule
    {
        public DaySchedule(string queue, DateOnly date, IReadOnlyList<CellState> cells)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(queue);
            DayGridHelper.EnsureFullDay(cells, nameof(cells));
            Queue = queue;
            Date = date;
            Cells = Array.AsReadOnly(cells.ToArray());
        }

        /// <summary>The queue, for example "1.1".</summary>
        public string Queue { get; }

        /// <summary>The schedule date in Europe/Kyiv.</summary>
        public DateOnly Date { get; }

        /// <summary>The 48 half-hour cells of the day.</summary>
        public IReadOnlyList<CellState> Cells { get; }

        /// <summary>
        /// Returns the outage intervals of the day, merged from the cells.
        /// </summary>
        public IReadOnlyList<ShutdownInterval> GetIntervals()
        {
            return IntervalMerger.Merge(Cells);
        }
    }
}
