using Svitlo_Contracts.Schedules;
using Svitlo_Core.Schedule;

namespace Svitlo_Api.Tests.Services
{
    /// <summary>
    /// The API stores <see cref="CellState"/> values and casts them straight to <see cref="IntervalKind"/>, so the two
    /// enums must keep the same numbers.
    /// </summary>
    public class ContractValueTests
    {
        [Fact(DisplayName = "Keeps the contract's interval kinds numerically equal to the core's outage states")]
        public void IntervalKind_MatchesCellState()
        {
            Assert.Equal((int)CellState.Definite, (int)IntervalKind.Definite);
            Assert.Equal((int)CellState.Possible, (int)IntervalKind.Possible);
            Assert.Equal(2, Enum.GetValues<IntervalKind>().Length);
        }
    }
}
