using System.Runtime.CompilerServices;
using Svitlo_Api.Dto;
using Svitlo_Api.Exceptions;
using Svitlo_Api.Services.Interfaces;

namespace Svitlo_Api.Tests.TestInfrastructure
{
    /// <summary>A Claude stand-in for the Ask tests: returns a set draft and answer, and records what it was given.</summary>
    public sealed class FakeAskModel : IAskModel
    {
        public bool IsConfigured { get; set; } = true;

        /// <summary>The query step 1 returns; null means "not usable JSON".</summary>
        public AskQueryDraft? Draft { get; set; } = new AskQueryDraft("1.1", new[] { "2026-12-03" }, "", "", "any", "outages", "uk");

        /// <summary>When set, step 1 throws it.</summary>
        public AskModelException? UnderstandFailure { get; set; }

        /// <summary>The answer pieces step 2 yields.</summary>
        public IReadOnlyList<string> AnswerParts { get; set; } = new[] { "Світла не буде ", "з 08:00 до 11:30." };

        /// <summary>When set, step 2 throws it after the answer pieces.</summary>
        public Exception? AnswerFailure { get; set; }

        /// <summary>When true, step 2 waits for cancellation after the answer pieces.</summary>
        public bool WaitAfterAnswer { get; set; }

        public AskContext? LastContext { get; private set; }

        public AskPlan? LastPlan { get; private set; }

        public string? LastQuestion { get; private set; }

        /// <summary>Completes when step 2 sees its cancellation token cancelled.</summary>
        public TaskCompletionSource AnswerCancelled { get; } = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<AskQueryDraft?> UnderstandAsync(string question, AskContext context, CancellationToken cancellationToken)
        {
            LastQuestion = question;
            LastContext = context;
            if (UnderstandFailure != null)
            {
                throw UnderstandFailure;
            }

            return Task.FromResult(Draft);
        }

        public async IAsyncEnumerable<string> AnswerAsync(
            string question,
            AskPlan plan,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            LastPlan = plan;
            foreach (string part in AnswerParts)
            {
                yield return part;
            }

            if (AnswerFailure != null)
            {
                throw AnswerFailure;
            }

            if (WaitAfterAnswer)
            {
                try
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }
                finally
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        AnswerCancelled.TrySetResult();
                    }
                }
            }
        }
    }
}
