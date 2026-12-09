using Svitlo_Core.Schedule;

namespace Svitlo_Desktop.Models
{
    /// <summary>
    /// One half-hour cell of the timeline (FR-12, FR-14). <see cref="Change"/> is Unchanged when no diff is shown.
    /// <see cref="Tooltip"/> describes the cell in words, so the change does not depend on colour (NFR-10).
    /// </summary>
    public sealed record TimelineCell(int Index, CellState State, CellChange Change, string Tooltip)
    {
        /// <summary>Returns the tooltip text, which screen readers announce for the cell (NFR-10).</summary>
        public override string ToString()
        {
            return Tooltip;
        }
    }
}
