using System.Globalization;

namespace Svitlo_Desktop.Exceptions
{
    /// <summary>A refresh could not read the schedule. The message is shown in the status bar (FR-5, FR-16).</summary>
    public sealed class ScheduleFetchException : Exception
    {
        public ScheduleFetchException(string message)
            : base(message)
        {
        }

        public ScheduleFetchException(string message, Exception innerException)
            : base(message, innerException)
        {
        }

        private ScheduleFetchException(string message, bool isTimeout)
            : base(message)
        {
            IsTimeout = isTimeout;
        }

        /// <summary>True when the refresh ran out of time; the message is then "Timed out after N s".</summary>
        public bool IsTimeout { get; }

        public static ScheduleFetchException TimedOut(TimeSpan timeout)
        {
            return new ScheduleFetchException("Timed out after " + timeout.TotalSeconds.ToString(CultureInfo.InvariantCulture) + " s", true);
        }
    }
}
