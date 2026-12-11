using System.Text.Json.Serialization;

namespace Svitlo_Contracts.Ask
{
    /// <summary>What a question asks about.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<AskTopic>))]
    public enum AskTopic
    {
        /// <summary>When there are outages.</summary>
        Outages = 0,

        /// <summary>When there is power.</summary>
        Power = 1,

        /// <summary>How the schedule changed between versions.</summary>
        Changes = 2,
    }
}
