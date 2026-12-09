namespace Svitlo_Core.Schedule
{
    /// <summary>
    /// One outage interval [Start, End) on a schedule date, in Europe/Kyiv wall-clock time with 30-minute resolution.
    /// </summary>
    public sealed record ShutdownInterval
    {
        public ShutdownInterval(int startCell, int endCell, CellState kind)
        {
            if (startCell < 0 || startCell >= DayGrid.CellsPerDay)
            {
                throw new ArgumentOutOfRangeException(nameof(startCell), startCell, "The start cell must be between 0 and " + (DayGrid.CellsPerDay - 1) + ".");
            }

            if (endCell <= startCell || endCell > DayGrid.CellsPerDay)
            {
                throw new ArgumentOutOfRangeException(nameof(endCell), endCell, "The end cell must be after the start cell and at most " + DayGrid.CellsPerDay + ".");
            }

            if (kind != CellState.Definite && kind != CellState.Possible)
            {
                throw new ArgumentException("An outage interval must be Definite or Possible.", nameof(kind));
            }

            StartCell = startCell;
            EndCell = endCell;
            Kind = kind;
        }

        /// <summary>The first cell of the interval (inclusive).</summary>
        public int StartCell { get; }

        /// <summary>The cell boundary where the interval ends (exclusive); 48 means 24:00.</summary>
        public int EndCell { get; }

        /// <summary>Definite or Possible.</summary>
        public CellState Kind { get; }

        /// <summary>The start as an offset from midnight.</summary>
        public TimeSpan Start => DayGrid.ToTimeOfDay(StartCell);

        /// <summary>The end as an offset from midnight; 24:00 is one day.</summary>
        public TimeSpan End => DayGrid.ToTimeOfDay(EndCell);

        /// <summary>Formats the interval as "HH:mm–HH:mm Kind", for example "08:00–11:30 Definite".</summary>
        public override string ToString()
        {
            return DayGrid.FormatRange(StartCell, EndCell) + " " + Kind;
        }
    }
}
