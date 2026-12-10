using Svitlo_Core.Schedule;
using Svitlo_Desktop.Helpers;
using Svitlo_Desktop.Models;
using Svitlo_Desktop.Tests.Core.TestData;

namespace Svitlo_Desktop.Tests.Models
{
    public class DayViewFactoryTests
    {
        private static IEnumerable<int> CellsWith(DayView view, CellChange change)
        {
            return view.Cells.Where(cell => cell.Change == change).Select(cell => cell.Index);
        }

        [Fact(DisplayName = "Shows 48 cells and the interval list, without change marks, when there is no previous version")]
        public void Create_NoPrevious_ShowsIntervalsOnly()
        {
            DayView view = DayViewFactory.Create(CellsBuilder.With((16, 23, CellState.Definite)), null);

            Assert.Equal(48, view.Cells.Count);
            Assert.All(view.Cells, cell => Assert.Equal(CellChange.Unchanged, cell.Change));
            Assert.Equal(new[] { "08:00–11:30 Definite" }, view.Lines);
            Assert.Equal(CellState.Definite, view.Cells[16].State);
            Assert.Equal(CellState.On, view.Cells[23].State);
            Assert.False(view.IsDiff);
        }

        [Fact(DisplayName = "Marks a longer outage as added for the new half-hours and keeps the old ones neutral")]
        public void Create_LongerOutage_MarksAddedCells()
        {
            DayView view = DayViewFactory.Create(
                CellsBuilder.With((20, 28, CellState.Definite)),
                CellsBuilder.With((20, 24, CellState.Definite)));

            Assert.Equal(new[] { 24, 25, 26, 27 }, CellsWith(view, CellChange.Added));
            Assert.Empty(CellsWith(view, CellChange.Removed));
            Assert.Contains("Added 12:00–14:00", view.Lines);
            Assert.True(view.IsDiff);
        }

        [Fact(DisplayName = "Marks a cancelled outage as removed")]
        public void Create_CancelledOutage_MarksRemovedCells()
        {
            DayView view = DayViewFactory.Create(CellsBuilder.AllOn(), CellsBuilder.With((20, 24, CellState.Definite)));

            Assert.Equal(new[] { 20, 21, 22, 23 }, CellsWith(view, CellChange.Removed));
            Assert.Equal(new[] { "No outages", "Removed 10:00–12:00" }, view.Lines);
        }

        [Fact(DisplayName = "Marks a switch from Definite to Possible as a kind change and lists it in words")]
        public void Create_KindChange_MarksAndDescribesIt()
        {
            DayView view = DayViewFactory.Create(
                CellsBuilder.With((24, 26, CellState.Possible)),
                CellsBuilder.With((24, 26, CellState.Definite)));

            Assert.Equal(new[] { 24, 25 }, CellsWith(view, CellChange.KindChanged));
            Assert.Equal(CellState.Possible, view.Cells[24].State);
            Assert.Contains("Kind changed 12:00–13:00 Definite→Possible", view.Lines);
            Assert.Equal("12:00–12:30 Possible · Kind changed (was Definite)", view.Cells[24].Tooltip);
        }

        [Fact(DisplayName = "Describes every changed cell in its tooltip, so the change does not depend on colour")]
        public void Create_ChangedCells_HaveDescriptiveTooltips()
        {
            DayView view = DayViewFactory.Create(
                CellsBuilder.With((0, 1, CellState.Definite)),
                CellsBuilder.With((1, 2, CellState.Possible)));

            Assert.Equal("00:00–00:30 Definite · Added (was On)", view.Cells[0].Tooltip);
            Assert.Equal("00:30–01:00 On · Removed (was Possible)", view.Cells[1].Tooltip);
            Assert.Equal("01:00–01:30 On", view.Cells[2].Tooltip);
        }

        [Fact(DisplayName = "Shows a December fetch at 10:15 UTC as 12:15 Kyiv time, whatever the PC's time zone")]
        public void KyivTimestamp_December_IsUtcPlusTwo()
        {
            Assert.Equal("03.12.2026 12:15", DisplayFormatHelper.KyivTimestamp(new DateTimeOffset(2026, 12, 3, 10, 15, 0, TimeSpan.Zero)));
        }

        [Fact(DisplayName = "Shows a dash when the site's update time is missing")]
        public void WallClock_Missing_ShowsDash()
        {
            Assert.Equal("—", DisplayFormatHelper.WallClock(null));
            Assert.Equal("03.12.2026 11:05", DisplayFormatHelper.WallClock(new DateTime(2026, 12, 3, 11, 5, 0)));
        }
    }
}
