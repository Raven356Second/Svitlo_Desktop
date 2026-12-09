namespace Svitlo_Desktop.Services
{
    /// <summary>What a running fetch reports to the UI (FR-6).</summary>
    public enum FetchProgress
    {
        /// <summary>The page loaded without the schedule; show the browser panel so the user can complete the check.</summary>
        ChallengeShown = 1,
        /// <summary>The schedule became readable after a challenge; the panel can collapse.</summary>
        ChallengeCleared = 2,
    }
}
