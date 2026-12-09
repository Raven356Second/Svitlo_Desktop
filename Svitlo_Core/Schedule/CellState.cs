namespace Svitlo_Core.Schedule
{
    /// <summary>
    /// The power state of one half-hour cell of a schedule day.
    /// </summary>
    public enum CellState
    {
        /// <summary>Power is on.</summary>
        On = 0,

        /// <summary>A planned outage.</summary>
        Definite = 1,

        /// <summary>An outage that may happen.</summary>
        Possible = 2,
    }
}
