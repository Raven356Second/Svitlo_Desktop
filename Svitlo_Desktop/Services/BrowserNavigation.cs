namespace Svitlo_Desktop.Services
{
    /// <summary>
    /// The end of one page navigation, as the browser reports it.
    /// </summary>
    /// <param name="IsSuccess">Whether the page loaded.</param>
    /// <param name="HttpStatusCode">The HTTP status, or 0 when there was no HTTP response.</param>
    /// <param name="ErrorStatus">The browser's error name, for example "ConnectionAborted"; "Unknown" when successful.</param>
    public sealed record BrowserNavigation(bool IsSuccess, int HttpStatusCode, string ErrorStatus);
}
