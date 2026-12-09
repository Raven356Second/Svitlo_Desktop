namespace Svitlo_Desktop.Models
{
    /// <summary>
    /// One entry of the history list (FR-13): a version, or the "Whole day" comparison (FR-15) when
    /// <see cref="Version"/> is null.
    /// </summary>
    public sealed record HistoryEntry(int? Version, string Label)
    {
        public const string WholeDayLabel = "Whole day";

        public bool IsWholeDay => Version == null;

        public static HistoryEntry WholeDay()
        {
            return new HistoryEntry(null, WholeDayLabel);
        }

        /// <summary>Returns the label, which screen readers announce for the list item (NFR-10).</summary>
        public override string ToString()
        {
            return Label;
        }
    }
}
