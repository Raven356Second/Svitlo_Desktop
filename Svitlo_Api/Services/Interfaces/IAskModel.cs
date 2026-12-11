using Svitlo_Api.Dto;

namespace Svitlo_Api.Services.Interfaces
{
    /// <summary>
    /// The two Claude requests behind Ask (FR-32). Failures and refusals are reported as
    /// <see cref="Svitlo_Api.Exceptions.AskModelException"/>.
    /// </summary>
    public interface IAskModel
    {
        /// <summary>True when an Anthropic key is configured.</summary>
        bool IsConfigured { get; }

        /// <summary>Turns the question into a query with structured output; null when Claude's output is not valid JSON.</summary>
        Task<AskQueryDraft?> UnderstandAsync(string question, AskContext context, CancellationToken cancellationToken);

        /// <summary>Streams the answer text, built only from <paramref name="plan"/>'s data.</summary>
        IAsyncEnumerable<string> AnswerAsync(string question, AskPlan plan, CancellationToken cancellationToken);
    }
}
