namespace Svitlo_Api.Data
{
    /// <summary>One outage interval of a version, in half-hour cells. Stored in the <c>ShutdownIntervals</c> table.</summary>
    public class SnapshotInterval
    {
        public long Id { get; set; }

        public long SnapshotId { get; set; }

        /// <summary>0–47.</summary>
        public byte StartCell { get; set; }

        /// <summary>1–48; 48 is 24:00.</summary>
        public byte EndCell { get; set; }

        /// <summary>1 Definite, 2 Possible (the <c>CellState</c> values).</summary>
        public byte Kind { get; set; }
    }
}
