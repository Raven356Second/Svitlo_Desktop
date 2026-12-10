namespace Svitlo_Core.Schedule
{
    /// <summary>
    /// The comparison result for one half-hour cell.
    /// </summary>
    /// <param name="Cell">The cell index, 0 to 47.</param>
    /// <param name="Previous">The state in the earlier version, or null when there is no earlier version.</param>
    /// <param name="Current">The state in the version being shown.</param>
    /// <param name="Change">How the cell changed.</param>
    public sealed record CellDiff(int Cell, CellState? Previous, CellState Current, CellChange Change);
}
