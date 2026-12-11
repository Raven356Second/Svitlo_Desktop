namespace Svitlo_Api.Dto
{
    /// <summary>The <c>Anthropic</c> section (FR-32). The key comes from user secrets or <c>Anthropic__ApiKey</c>, never a committed file.</summary>
    public sealed class AnthropicOptions
    {
        public const string SectionName = "Anthropic";

        /// <summary>The Anthropic API key. Without one, Ask answers 503 and everything else works.</summary>
        public string? ApiKey { get; set; }

        public string Model { get; set; } = "claude-opus-5-5";
    }
}
