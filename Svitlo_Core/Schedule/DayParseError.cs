namespace Svitlo_Core.Schedule
{
    /// <summary>
    /// A day or queue entry that could not be parsed. Other entries of the same data are still parsed.
    /// </summary>
    /// <param name="QueueKey">The queue, or the raw site key when it is not a known queue; null when the whole day failed.</param>
    /// <param name="Date">The schedule date, or null when the day key itself could not be read.</param>
    /// <param name="Message">What was wrong.</param>
    public sealed record DayParseError(string? QueueKey, DateOnly? Date, string Message);
}
