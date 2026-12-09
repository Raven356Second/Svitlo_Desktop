using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Svitlo_Core.Schedule
{
    /// <summary>
    /// Computes the content hash of a schedule day, used to skip saving a version identical to the latest one
    /// (docs/requirements.md, FR-9). The hash covers only the intervals (start, end, kind), in any order.
    /// </summary>
    public static class ContentHasher
    {
        /// <summary>
        /// Returns the lowercase hex SHA-256 hash of the intervals. The order of the intervals does not matter.
        /// </summary>
        public static string Compute(IEnumerable<ShutdownInterval> intervals)
        {
            ArgumentNullException.ThrowIfNull(intervals);

            IEnumerable<ShutdownInterval> ordered = intervals
                .OrderBy(interval => interval.StartCell)
                .ThenBy(interval => interval.EndCell)
                .ThenBy(interval => interval.Kind);

            StringBuilder canonical = new StringBuilder();
            foreach (ShutdownInterval interval in ordered)
            {
                canonical.Append(interval.StartCell.ToString(CultureInfo.InvariantCulture))
                    .Append('-')
                    .Append(interval.EndCell.ToString(CultureInfo.InvariantCulture))
                    .Append('-')
                    .Append(interval.Kind.ToString())
                    .Append(';');
            }

            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString()));
            return Convert.ToHexStringLower(hash);
        }

        /// <summary>
        /// Returns the content hash of a day given as 48 cells.
        /// </summary>
        public static string Compute(IReadOnlyList<CellState> cells)
        {
            return Compute(IntervalMerger.Merge(cells));
        }
    }
}
