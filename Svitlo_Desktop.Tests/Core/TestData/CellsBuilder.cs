using Svitlo_Core.Helpers;
using Svitlo_Core.Schedule;

namespace Svitlo_Desktop.Tests.Core.TestData
{
    /// <summary>
    /// Builds the 48 cells of a test day from outage ranges given as cell indexes.
    /// </summary>
    internal static class CellsBuilder
    {
        public static CellState[] AllOn()
        {
            return new CellState[DayGridHelper.CellsPerDay];
        }

        public static CellState[] With(params (int Start, int End, CellState Kind)[] ranges)
        {
            CellState[] cells = AllOn();
            foreach ((int start, int end, CellState kind) in ranges)
            {
                for (int cell = start; cell < end; cell++)
                {
                    cells[cell] = kind;
                }
            }

            return cells;
        }
    }
}
