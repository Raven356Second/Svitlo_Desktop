using Microsoft.Extensions.Logging.Abstractions;
using Svitlo_Contracts.Ask;
using Svitlo_Desktop.Dto;
using Svitlo_Desktop.Exceptions;
using Svitlo_Desktop.Tests.TestDoubles;
using Svitlo_Desktop.ViewModels;

namespace Svitlo_Desktop.Tests.ViewModels
{
    public class AskViewModelTests
    {
        private static readonly AskQueryDto Query = new AskQueryDto(
            "3.1", new[] { new DateOnly(2026, 12, 12) }, 36, 48, AskOutageKind.Any, AskTopic.Outages, "uk");

        private readonly FakeApiClient _api = new FakeApiClient();

        private AskViewModel CreateViewModel(string question = "коли ввечері не буде світла?")
        {
            return new AskViewModel(_api, NullLogger<AskViewModel>.Instance) { Queue = "3.1", Question = question };
        }

        [Fact(DisplayName = "Shows how the question was understood and builds the answer from the streamed pieces")]
        public async Task Ask_Stream_ShowsUnderstoodAndAnswer()
        {
            _api.AskEvents.Add(new AskUnderstood(Query));
            _api.AskEvents.Add(new AskText("Світла не буде "));
            _api.AskEvents.Add(new AskText("з 18:00 до 19:00."));
            AskViewModel viewModel = CreateViewModel("  коли ввечері не буде світла?  ");

            await viewModel.AskCommand.ExecuteAsync(null);

            Assert.Equal("Queue 3.1 · 12.12 · 18:00–24:00 · outages", viewModel.UnderstoodText);
            Assert.Equal("Світла не буде з 18:00 до 19:00.", viewModel.AnswerText);
            Assert.Null(viewModel.ErrorText);
            Assert.False(viewModel.IsAsking);
            Assert.Equal(("коли ввечері не буде світла?", "3.1"), Assert.Single(_api.Asks));
        }

        [Theory(DisplayName = "Shows a message and sends nothing for an empty question")]
        [InlineData("")]
        [InlineData("   ")]
        public async Task Ask_EmptyQuestion_SendsNothing(string question)
        {
            AskViewModel viewModel = CreateViewModel(question);

            await viewModel.AskCommand.ExecuteAsync(null);

            Assert.Equal(AskViewModel.EmptyQuestionMessage, viewModel.ErrorText);
            Assert.Empty(_api.Asks);
        }

        [Fact(DisplayName = "Shows a message and sends nothing for a question over the length limit")]
        public async Task Ask_TooLong_SendsNothing()
        {
            AskViewModel viewModel = CreateViewModel(new string('x', AskRequest.MaxQuestionLength + 1));

            await viewModel.AskCommand.ExecuteAsync(null);

            Assert.Contains(AskRequest.MaxQuestionLength.ToString(), viewModel.ErrorText);
            Assert.Empty(_api.Asks);
        }

        [Fact(DisplayName = "Asks for a queue first and sends nothing when no queue is selected")]
        public async Task Ask_NoQueue_SendsNothing()
        {
            AskViewModel viewModel = CreateViewModel();
            viewModel.Queue = null;

            await viewModel.AskCommand.ExecuteAsync(null);

            Assert.Equal(AskViewModel.SelectQueueMessage, viewModel.ErrorText);
            Assert.Empty(_api.Asks);
        }

        [Fact(DisplayName = "Keeps the text so far and shows the error when the answer stops early")]
        public async Task Ask_Failed_KeepsTextAndShowsError()
        {
            _api.AskEvents.Add(new AskUnderstood(Query));
            _api.AskEvents.Add(new AskText("Partial"));
            _api.AskEvents.Add(new AskFailed("Claude declined to answer."));
            AskViewModel viewModel = CreateViewModel();

            await viewModel.AskCommand.ExecuteAsync(null);

            Assert.Equal("Partial", viewModel.AnswerText);
            Assert.Equal("Claude declined to answer.", viewModel.ErrorText);
        }

        [Fact(DisplayName = "Shows that Ask is not available when the server has no key, without reporting a connection failure")]
        public async Task Ask_Unavailable_ShowsMessage()
        {
            _api.AskFailure = new AskUnavailableException(AskEventNames.NotAvailableTitle);
            AskViewModel viewModel = CreateViewModel();
            int connectionFailures = 0;
            viewModel.ConnectionFailed += (sender, exception) => connectionFailures++;

            await viewModel.AskCommand.ExecuteAsync(null);

            Assert.Equal(AskEventNames.NotAvailableTitle, viewModel.ErrorText);
            Assert.Equal(0, connectionFailures);
        }

        [Fact(DisplayName = "Asks the user to wait a minute when the server answers 429 without a reason")]
        public async Task Ask_429_ShowsTooMany()
        {
            _api.AskFailure = new ApiRequestException(429, "The server answered HTTP 429.");
            AskViewModel viewModel = CreateViewModel();

            await viewModel.AskCommand.ExecuteAsync(null);

            Assert.Equal(AskViewModel.TooManyQuestionsMessage, viewModel.ErrorText);
        }

        [Fact(DisplayName = "Shows the server's reason for a 429, such as the daily limit")]
        public async Task Ask_429WithReason_ShowsReason()
        {
            _api.AskFailure = new ApiRequestException(429, "You have asked as many questions as allowed today. Try again tomorrow.");
            AskViewModel viewModel = CreateViewModel();

            await viewModel.AskCommand.ExecuteAsync(null);

            Assert.Equal("You have asked as many questions as allowed today. Try again tomorrow.", viewModel.ErrorText);
        }

        [Fact(DisplayName = "Shows a generic message, and does not crash, on an unexpected failure")]
        public async Task Ask_UnexpectedFailure_ShowsGenericMessage()
        {
            _api.AskFailure = new InvalidOperationException("boom");
            AskViewModel viewModel = CreateViewModel();

            await viewModel.AskCommand.ExecuteAsync(null);

            Assert.Equal(AskViewModel.UnexpectedErrorMessage, viewModel.ErrorText);
            Assert.False(viewModel.IsAsking);
        }

        [Fact(DisplayName = "Hands an expired session or an unreachable server to the main window")]
        public async Task Ask_SessionExpired_RaisesConnectionFailed()
        {
            _api.AskFailure = new SessionExpiredException(SessionExpiredException.ExpiredMessage);
            AskViewModel viewModel = CreateViewModel();
            Exception? reported = null;
            viewModel.ConnectionFailed += (sender, exception) => reported = exception;

            await viewModel.AskCommand.ExecuteAsync(null);

            Assert.IsType<SessionExpiredException>(reported);
            Assert.False(viewModel.IsAsking);
        }

        [Fact(DisplayName = "Stop ends the answer, keeps the text so far and adds nothing that arrives later")]
        public async Task Stop_WhileStreaming_KeepsTextSoFar()
        {
            TaskCompletionSource gate = new TaskCompletionSource();
            _api.AskGate = gate.Task;
            _api.AskEvents.Add(new AskText("First "));
            _api.AskEvents.Add(new AskText("second"));
            AskViewModel viewModel = CreateViewModel();

            Task asking = viewModel.AskCommand.ExecuteAsync(null);
            Assert.True(viewModel.IsAsking);
            Assert.True(viewModel.StopCommand.CanExecute(null));
            viewModel.StopCommand.Execute(null);
            gate.SetResult();
            await asking;

            Assert.Equal("First ", viewModel.AnswerText);
            Assert.False(viewModel.IsAsking);
            Assert.False(viewModel.StopCommand.CanExecute(null));
        }

        [Fact(DisplayName = "A new question cancels the running answer and shows only the new one")]
        public async Task Ask_WhileStreaming_ReplacesAnswer()
        {
            TaskCompletionSource gate = new TaskCompletionSource();
            _api.AskGate = gate.Task;
            _api.AskEvents.Add(new AskText("Old "));
            _api.AskEvents.Add(new AskText("answer"));
            AskViewModel viewModel = CreateViewModel();
            Task first = viewModel.AskCommand.ExecuteAsync(null);

            _api.AskEvents.Clear();
            _api.AskEvents.Add(new AskText("New answer"));
            _api.AskGate = Task.CompletedTask;
            viewModel.Question = "а завтра?";
            await viewModel.AskCommand.ExecuteAsync(null);
            gate.SetResult();
            await first;

            Assert.Equal("New answer", viewModel.AnswerText);
            Assert.False(viewModel.IsAsking);
            Assert.Equal(2, _api.Asks.Count);
        }
    }
}
