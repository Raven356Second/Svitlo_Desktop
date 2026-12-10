using System.Text.Json.Serialization;

namespace Svitlo_Contracts.Schedules
{
    /// <summary>What the API did with one queue and date of a submission (FR-9, FR-20).</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<DaySubmissionStatus>))]
    public enum DaySubmissionStatus
    {
        /// <summary>A new version was saved.</summary>
        Saved = 0,

        /// <summary>The latest version already has the same intervals.</summary>
        Unchanged = 1,

        /// <summary>The site's update time is older than the latest version's.</summary>
        Stale = 2,

        /// <summary>The day could not be parsed.</summary>
        ParseError = 3,

        /// <summary>Saving kept conflicting with concurrent submissions.</summary>
        Failed = 4,
    }
}
