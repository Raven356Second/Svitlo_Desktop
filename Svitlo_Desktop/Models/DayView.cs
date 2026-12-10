namespace Svitlo_Desktop.Models
{
    /// <summary>
    /// What the timeline area shows for one version, or for a comparison of two versions.
    /// </summary>
    /// <param name="Cells">The 48 cells.</param>
    /// <param name="Lines">The interval list, followed by the change ranges when a diff is shown (FR-12, FR-14).</param>
    /// <param name="IsDiff">Whether a previous version was compared, so the legend is shown.</param>
    public sealed record DayView(IReadOnlyList<TimelineCell> Cells, IReadOnlyList<string> Lines, bool IsDiff);
}
