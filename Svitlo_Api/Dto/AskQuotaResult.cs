namespace Svitlo_Api.Dto
{
    /// <summary>Whether a question fits the Ask caps (FR-32).</summary>
    public enum AskQuotaResult
    {
        Allowed = 0,

        /// <summary>The account used up its questions for the day.</summary>
        DailyLimitReached = 1,

        /// <summary>All accounts together used up this minute's questions.</summary>
        ServerBusy = 2,

        /// <summary>All accounts together used up the server's questions for the day.</summary>
        ServerDailyLimitReached = 3,
    }
}
