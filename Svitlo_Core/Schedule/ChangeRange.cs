using Svitlo_Core.Helpers;

namespace Svitlo_Core.Schedule
{
    /// <summary>
    /// A run of adjacent cells with the same change, used for the text list next to the timeline.
    /// </summary>
    /// <param name="Change">Added, Removed or KindChanged.</param>
    /// <param name="StartCell">The first cell (inclusive).</param>
    /// <param name="EndCell">The cell boundary where the run ends (exclusive).</param>
    /// <param name="From">The state in the earlier version.</param>
    /// <param name="To">The state in the version being shown.</param>
    public sealed record ChangeRange(CellChange Change, int StartCell, int EndCell, CellState From, CellState To)
    {
        /// <summary>
        /// Describes the range, for example "Added 12:00–14:00", "Removed 10:00–12:00"
        /// or "Kind changed 12:00–13:00 Definite→Possible".
        /// </summary>
        public override string ToString()
        {
            string range = DayGridHelper.FormatRange(StartCell, EndCell);
            switch (Change)
            {
                case CellChange.Added:
                    return "Added " + range;
                case CellChange.Removed:
                    return "Removed " + range;
                case CellChange.KindChanged:
                    return "Kind changed " + range + " " + From + "→" + To;
                default:
                    return "Unchanged " + range;
            }
        }
    }
}
