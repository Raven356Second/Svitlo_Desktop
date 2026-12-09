using Svitlo_Core.Schedule;
using Svitlo_Desktop.Tests.Core.TestData;

namespace Svitlo_Desktop.Tests.Core
{
    public class ContentHasherTests
    {
        [Fact(DisplayName = "Gives the same hash for the same intervals in a different order")]
        public void Compute_DifferentOrder_SameHash()
        {
            ShutdownInterval morning = new ShutdownInterval(2, 6, CellState.Definite);
            ShutdownInterval evening = new ShutdownInterval(40, 44, CellState.Possible);

            string forward = ContentHasher.Compute(new[] { morning, evening });
            string backward = ContentHasher.Compute(new[] { evening, morning });

            Assert.Equal(forward, backward);
        }

        [Fact(DisplayName = "Gives a different hash when only the kind of one interval differs")]
        public void Compute_DifferentKind_DifferentHash()
        {
            string definite = ContentHasher.Compute(new[] { new ShutdownInterval(2, 6, CellState.Definite) });
            string possible = ContentHasher.Compute(new[] { new ShutdownInterval(2, 6, CellState.Possible) });

            Assert.NotEqual(definite, possible);
        }

        [Fact(DisplayName = "Gives a different hash for a day without outages than for a day with one")]
        public void Compute_EmptyDay_DiffersFromDayWithOutage()
        {
            string empty = ContentHasher.Compute(Array.Empty<ShutdownInterval>());
            string withOutage = ContentHasher.Compute(new[] { new ShutdownInterval(0, 1, CellState.Definite) });

            Assert.NotEqual(empty, withOutage);
        }

        [Fact(DisplayName = "Keeps the stored hash format stable: fixed kind codes, sorted 'start-end-code;' entries")]
        public void Compute_KnownIntervals_MatchesPinnedHash()
        {
            ShutdownInterval[] intervals =
            {
                new ShutdownInterval(40, 44, CellState.Possible),
                new ShutdownInterval(2, 6, CellState.Definite),
            };

            Assert.Equal("fc074476fb4f4d7d1a7b2741bdd44a398bb59c6d0a6e07c0980449e588fb4620", ContentHasher.Compute(intervals));
            Assert.Equal("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", ContentHasher.Compute(Array.Empty<ShutdownInterval>()));
        }

        [Fact(DisplayName = "Gives the same hash for a day given as cells and as its merged intervals")]
        public void Compute_CellsAndIntervals_SameHash()
        {
            CellState[] cells = CellsBuilder.With((10, 14, CellState.Definite), (30, 31, CellState.Possible));

            string fromCells = ContentHasher.Compute(cells);
            string fromIntervals = ContentHasher.Compute(IntervalMerger.Merge(cells));

            Assert.Equal(fromIntervals, fromCells);
            Assert.Equal(64, fromCells.Length);
        }
    }
}
