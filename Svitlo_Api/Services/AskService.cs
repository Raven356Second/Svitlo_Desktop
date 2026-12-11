using System.Diagnostics;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Svitlo_Api.Dto;
using Svitlo_Api.Exceptions;
using Svitlo_Api.Helpers;
using Svitlo_Api.Services.Interfaces;
using Svitlo_Contracts.Ask;
using Svitlo_Contracts.Schedules;
using Svitlo_Core.Helpers;

namespace Svitlo_Api.Services
{
    /// <summary>Answers a question about the stored schedule with Claude (FR-31, FR-32).</summary>
    public sealed class AskService
    {
        /// <summary>The most versions of one date sent to Claude for a question about changes.</summary>
        public const int MaxVersionsPerDate = 20;

        /// <summary>The most dates with data listed for Claude in step 1.</summary>
        private const int MaxListedDates = 14;

        private const string FailedMessage = "Something went wrong while answering. Try again.";

        private readonly IAskModel _model;
        private readonly ScheduleQueryService _queries;
        private readonly TimeProvider _time;
        private readonly ILogger<AskService> _logger;

        public AskService(IAskModel model, ScheduleQueryService queries, TimeProvider time, ILogger<AskService> logger)
        {
            _model = model;
            _queries = queries;
            _time = time;
            _logger = logger;
        }

        public bool IsAvailable => _model.IsConfigured;

        /// <summary>
        /// Step 1 and the data read: asks Claude for a query, checks it and loads the versions it names. Returns null when
        /// Claude's output was not usable JSON. Throws <see cref="AskModelException"/> when Claude failed or declined.
        /// </summary>
        public async Task<AskPlan?> PlanAsync(AskRequest request, Guid accountId, CancellationToken cancellationToken)
        {
            DateOnly today = KyivTimeHelper.Today(_time.GetUtcNow());
            IReadOnlyList<DateOnly> datesWithData = await _queries.GetDatesAsync(request.Queue, cancellationToken);
            AskContext context = new AskContext(today, request.Queue, datesWithData.Take(MaxListedDates).ToList());

            AskQueryDraft? draft = await _model.UnderstandAsync(request.Question, context, cancellationToken);
            if (draft == null)
            {
                _logger.LogWarning("Ask by {AccountId}: Claude returned no usable query.", accountId);
                return null;
            }

            AskQueryDto query = AskQueryHelper.Check(draft, request.Queue, today);
            int versionsPerDate = query.Topic == AskTopic.Changes ? MaxVersionsPerDate : 1;
            List<AskDayData> days = new List<AskDayData>();
            foreach (DateOnly date in query.Dates)
            {
                IReadOnlyList<VersionDto> versions = await _queries.GetLatestVersionsAsync(query.Queue, date, versionsPerDate, cancellationToken);
                days.Add(new AskDayData(date, versions));
            }

            _logger.LogInformation(
                "Ask by {AccountId}: {QuestionLength} characters understood as {Query}.",
                accountId,
                request.Question.Length,
                AskDataHelper.FormatQuery(query));
            return new AskPlan(query, AskDataHelper.FormatDays(days), today);
        }

        /// <summary>
        /// Step 2 as server-sent events: the query first, then the answer text as it arrives, then <c>done</c>, or
        /// <c>error</c> when Claude fails or declines part way. Cancellation ends the stream and cancels the Claude request.
        /// </summary>
        public async IAsyncEnumerable<SseItem<string>> StreamAsync(
            string question,
            AskPlan plan,
            Guid accountId,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return Event(AskEventNames.Query, plan.Query);

            Stopwatch stopwatch = Stopwatch.StartNew();
            int characters = 0;
            string? error = null;
            IAsyncEnumerator<string> answer = _model.AnswerAsync(question, plan, cancellationToken).GetAsyncEnumerator(cancellationToken);
            try
            {
                while (true)
                {
                    string text;
                    try
                    {
                        if (!await answer.MoveNextAsync())
                        {
                            break;
                        }

                        text = answer.Current;
                    }
                    catch (AskModelException exception)
                    {
                        _logger.LogWarning(exception, "Ask by {AccountId}: Claude stopped the answer.", accountId);
                        error = exception.Message;
                        break;
                    }
                    catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
                    {
                        _logger.LogError(exception, "Ask by {AccountId}: the answer failed.", accountId);
                        error = FailedMessage;
                        break;
                    }

                    characters += text.Length;
                    yield return Event(AskEventNames.Delta, new AskTextDto(text));
                }
            }
            finally
            {
                await answer.DisposeAsync();
            }

            _logger.LogInformation(
                "Ask by {AccountId}: answered {Characters} characters in {ElapsedMs} ms{Outcome}.",
                accountId,
                characters,
                stopwatch.ElapsedMilliseconds,
                error == null ? string.Empty : " and stopped with an error");
            if (error != null)
            {
                yield return Event(AskEventNames.Error, new AskErrorDto(error));
                yield break;
            }

            yield return new SseItem<string>("{}", AskEventNames.Done);
        }

        private static SseItem<string> Event<T>(string type, T payload)
        {
            return new SseItem<string>(JsonSerializer.Serialize(payload, JsonSerializerOptions.Web), type);
        }
    }
}
