using System.Net;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Svitlo_Contracts.Ask;
using Svitlo_Desktop.Dto;
using Svitlo_Desktop.Exceptions;
using Svitlo_Desktop.Helpers;
using Svitlo_Desktop.Services.Interfaces;

namespace Svitlo_Desktop.ViewModels
{
    /// <summary>
    /// The Ask panel (FR-31): a question about the stored schedule, how the server understood it, and the answer as it
    /// streams in. A new question or Stop cancels the running answer.
    /// </summary>
    public sealed partial class AskViewModel : ObservableObject
    {
        public const string EmptyQuestionMessage = "Type a question first.";
        public const string TooManyQuestionsMessage = "Too many questions, try again in a minute.";
        public const string UnexpectedErrorMessage = "Something went wrong while asking. Try again.";
        public const string SelectQueueMessage = "Select a queue first.";

        private readonly ISvitloApiClient _api;
        private readonly ILogger<AskViewModel> _logger;
        private readonly StringBuilder _answer = new StringBuilder();
        private CancellationTokenSource? _running;

        [ObservableProperty]
        private string _question = string.Empty;

        [ObservableProperty]
        private string? _queue;

        [ObservableProperty]
        private string? _understoodText;

        [ObservableProperty]
        private string _answerText = string.Empty;

        [ObservableProperty]
        private string? _errorText;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(StopCommand))]
        private bool _isAsking;

        public AskViewModel(ISvitloApiClient api, ILogger<AskViewModel> logger)
        {
            _api = api;
            _logger = logger;
        }

        /// <summary>Raised when a call fails for a reason the main window handles (server unavailable, session expired).</summary>
        public event EventHandler<Exception>? ConnectionFailed;

        public int MaxQuestionLength => AskRequest.MaxQuestionLength;

        /// <summary>Asks the question. Runs alongside an earlier answer only long enough to cancel it.</summary>
        [RelayCommand(AllowConcurrentExecutions = true)]
        private async Task AskAsync()
        {
            string question = Question.Trim();
            if (question.Length == 0)
            {
                ErrorText = EmptyQuestionMessage;
                return;
            }

            if (question.Length > AskRequest.MaxQuestionLength)
            {
                ErrorText = "The question can be at most " + AskRequest.MaxQuestionLength + " characters.";
                return;
            }

            if (Queue == null)
            {
                ErrorText = SelectQueueMessage;
                return;
            }

            CancellationTokenSource running = new CancellationTokenSource();
            CancellationTokenSource? previous = Interlocked.Exchange(ref _running, running);
            previous?.Cancel();
            CancellationToken token = running.Token;

            _answer.Clear();
            AnswerText = string.Empty;
            UnderstoodText = null;
            ErrorText = null;
            IsAsking = true;
            try
            {
                await foreach (AskStreamEvent streamEvent in _api.AskAsync(question, Queue, token))
                {
                    if (token.IsCancellationRequested)
                    {
                        break;
                    }

                    Apply(streamEvent);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (AskUnavailableException ex)
            {
                ErrorText = ex.Message;
            }
            catch (ApiRequestException ex) when (ex.StatusCode == (int)HttpStatusCode.TooManyRequests)
            {
                ErrorText = ex.Message.StartsWith(ApiRequestException.NoTitlePrefix, StringComparison.Ordinal) ? TooManyQuestionsMessage : ex.Message;
            }
            catch (ApiRequestException ex)
            {
                _logger.LogWarning("Ask failed: {Message}", ex.Message);
                ErrorText = ex.Message;
            }
            catch (Exception ex) when (ex is ApiUnavailableException || ex is SessionExpiredException)
            {
                ConnectionFailed?.Invoke(this, ex);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ask failed unexpectedly.");
                ErrorText = UnexpectedErrorMessage;
            }
            finally
            {
                if (Interlocked.CompareExchange(ref _running, null, running) == running)
                {
                    IsAsking = false;
                }

                running.Dispose();
            }
        }

        /// <summary>Stops the running answer; the text so far stays.</summary>
        [RelayCommand(CanExecute = nameof(IsAsking))]
        public void Stop()
        {
            CancellationTokenSource? running = Interlocked.Exchange(ref _running, null);
            running?.Cancel();
            IsAsking = false;
        }

        private void Apply(AskStreamEvent streamEvent)
        {
            switch (streamEvent)
            {
                case AskUnderstood understood:
                    UnderstoodText = DisplayFormatHelper.AskQuery(understood.Query);
                    break;
                case AskText text:
                    _answer.Append(text.Text);
                    AnswerText = _answer.ToString();
                    break;
                case AskFailed failed:
                    ErrorText = failed.Message;
                    break;
            }
        }
    }
}
