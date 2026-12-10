using Svitlo_Desktop.Dto;

namespace Svitlo_Desktop.Services.Interfaces
{
    /// <summary>
    /// Reads the schedule from the site (FR-5). It exposes no WebView2 types, so callers are tested without a browser.
    /// </summary>
    public interface IScheduleSource
    {
        /// <summary>
        /// Loads the page and returns the JSON text of <c>DisconSchedule.fact</c>. Throws <see cref="Svitlo_Desktop.Exceptions.ScheduleFetchException"/>
        /// on a timeout, a failed navigation or an unusable browser.
        /// </summary>
        Task<string> FetchAsync(IProgress<FetchProgress> progress, CancellationToken cancellationToken);
    }
}
