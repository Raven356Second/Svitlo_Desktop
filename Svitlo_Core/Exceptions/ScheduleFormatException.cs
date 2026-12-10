namespace Svitlo_Core.Exceptions
{
    /// <summary>
    /// Thrown when the schedule data as a whole cannot be read, for example when it is not JSON or has no "data" object.
    /// </summary>
    public sealed class ScheduleFormatException : Exception
    {
        public ScheduleFormatException(string message)
            : base(message)
        {
        }

        public ScheduleFormatException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
