using System.Text.Json.Serialization;

namespace Svitlo_Contracts.Ask
{
    /// <summary>Which outage kinds a question asks about.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<AskOutageKind>))]
    public enum AskOutageKind
    {
        /// <summary>Definite and Possible outages.</summary>
        Any = 0,

        /// <summary>Definite outages only.</summary>
        Definite = 1,

        /// <summary>Possible outages only.</summary>
        Possible = 2,
    }
}
