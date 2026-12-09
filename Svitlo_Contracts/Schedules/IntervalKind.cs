using System.Text.Json.Serialization;

namespace Svitlo_Contracts.Schedules
{
    /// <summary>The kind of an outage interval.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<IntervalKind>))]
    public enum IntervalKind
    {
        /// <summary>A scheduled outage.</summary>
        Definite = 1,

        /// <summary>A possible outage.</summary>
        Possible = 2,
    }
}
