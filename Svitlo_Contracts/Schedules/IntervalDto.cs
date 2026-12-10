namespace Svitlo_Contracts.Schedules
{
    /// <summary>One outage interval in half-hour cells of the schedule date (Europe/Kyiv wall-clock time).</summary>
    /// <param name="StartCell">The first cell, 0–47 (cell 0 is 00:00–00:30).</param>
    /// <param name="EndCell">The cell boundary where the interval ends, 1–48 (48 is 24:00).</param>
    /// <param name="Kind">Definite or Possible.</param>
    public sealed record IntervalDto(int StartCell, int EndCell, IntervalKind Kind);
}
