namespace Svitlo_Core.Schedule
{
    /// <summary>
    /// How one half-hour cell changed between two versions of a schedule day (docs/requirements.md, FR-14).
    /// </summary>
    public enum CellChange
    {
        /// <summary>The same state in both versions, or there is no earlier version.</summary>
        Unchanged = 0,

        /// <summary>An outage now, power on before. Shown in red.</summary>
        Added = 1,

        /// <summary>Power on now, an outage before. Shown in green.</summary>
        Removed = 2,

        /// <summary>An outage in both versions, but Definite and Possible swapped. Shown with an orange border.</summary>
        KindChanged = 3,
    }
}
