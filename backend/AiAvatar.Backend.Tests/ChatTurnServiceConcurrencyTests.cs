using AiAvatar.Backend.Models;
using AiAvatar.Backend.Services;
using AiAvatar.Backend.Services.Concurrency;
using AiAvatar.Backend.Services.LocalModel;
using AiAvatar.Backend.Services.Persistence;

namespace AiAvatar.Backend.Tests;

public sealed class ChatTurnServiceConcurrencyTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NewConversation_ConfirmsPromptOnlyAfterSuccessfulCommit(bool failCommit)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var assignedConversationId = Guid.NewGuid();
        var persistence = new InMemoryChatPersistence(assignedConversationId, failCommit);
        var generator = new BlockingDecisionGenerator();
        generator.ReleaseFirstCall();
        var service = new ChatTurnService(generator, persistence, persistence, new ConversationTurnGate());
        var request = new ChatRequest(null, Guid.NewGuid(), "hello");

        if (failCommit)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ExecuteAsync(request, cancellationToken));
            Assert.Null(generator.ConfirmedPrompt);
        }
        else
        {
            var committed = Assert.IsType<TurnCommitted>(await service.ExecuteAsync(request, cancellationToken));
            Assert.Equal(assignedConversationId, committed.Response.ConversationId);
            Assert.Equal((generator.FirstPromptTicket, assignedConversationId), generator.ConfirmedPrompt);
        }
    }

    [Fact]
    public async Task SameConversation_SecondTurnWaitsAndSeesFirstCommittedTurn()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var conversationId = Guid.NewGuid();
        var persistence = new InMemoryChatPersistence(conversationId);
        var generator = new BlockingDecisionGenerator();
        var service = new ChatTurnService(
            generator,
            persistence,
            persistence,
            new ConversationTurnGate());

        var firstTask = service.ExecuteAsync(
            new ChatRequest(conversationId, Guid.NewGuid(), "first user"),
            cancellationToken);

        await generator.FirstCallStarted.Task.WaitAsync(cancellationToken);

        var secondExecuteReturned = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var secondTask = Task.Run(
            async () =>
            {
                var pending = service.ExecuteAsync(
                    new ChatRequest(conversationId, Guid.NewGuid(), "second user"),
                    cancellationToken);
                secondExecuteReturned.TrySetResult(true);
                return await pending;
            },
            cancellationToken);

        // Calling ExecuteAsync runs synchronously until its first incomplete await.
        // With the first conversation lease held, the second call must return a pending
        // Task at the gate and therefore cannot reach history loading or model inference.
        await secondExecuteReturned.Task.WaitAsync(cancellationToken);
        Assert.False(generator.SecondCallStarted.Task.IsCompleted);
        Assert.DoesNotContain(
            persistence.BuiltContexts,
            context => context.CurrentUserMessage == "second user");

        generator.ReleaseFirstCall();

        var firstCommitted = Assert.IsType<TurnCommitted>(await firstTask);
        var secondCommitted = Assert.IsType<TurnCommitted>(await secondTask);

        Assert.Equal("test-model", firstCommitted.Response.Telemetry?.Model);
        Assert.Equal("test-model", secondCommitted.Response.Telemetry?.Model);

        await generator.SecondCallStarted.Task.WaitAsync(cancellationToken);

        var secondContext = Assert.Single(
            persistence.BuiltContexts, context => context.CurrentUserMessage == "second user");

        Assert.Collection(
            secondContext.Messages,
            message => Assert.Equal(new ChatMessage("user", "first user"), message),
            message => Assert.Equal(new ChatMessage("assistant", "first assistant"), message),
            message => Assert.Equal(new ChatMessage("user", "second user"), message));
    }

    private sealed class BlockingDecisionGenerator : IChatDecisionGenerator
    {
        public (string? ModelName, string Message) GetModelStatus() => ("test-model", "ready");

        public void InvalidateConversation(Guid conversationId) { }

        private readonly TaskCompletionSource<bool> _releaseFirst = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private int _callCount;

        public TaskCompletionSource<bool> FirstCallStarted { get; } = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<bool> SecondCallStarted { get; } = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public Guid FirstPromptTicket { get; } = Guid.NewGuid();
        public (Guid Ticket, Guid ConversationId)? ConfirmedPrompt { get; private set; }

        public void ConfirmConversation(Guid promptCacheTicket, Guid conversationId) =>
            ConfirmedPrompt = (promptCacheTicket, conversationId);

        public Task<ModelDecisionResult> CreateDecisionAsync(
            Guid? conversationId,
            IReadOnlyList<ChatMessage> messages,
            CancellationToken cancellationToken)
        {
            var call = Interlocked.Increment(ref _callCount);
            if (call == 1)
            {
                FirstCallStarted.TrySetResult(true);
                return CompleteFirstAsync(cancellationToken);
            }

            SecondCallStarted.TrySetResult(true);
            return Task.FromResult(Result("second assistant"));
        }

        public void ReleaseFirstCall() => _releaseFirst.TrySetResult(true);

        private async Task<ModelDecisionResult> CompleteFirstAsync(
            CancellationToken cancellationToken)
        {
            await _releaseFirst.Task.WaitAsync(cancellationToken);
            return Result("first assistant") with { PromptCacheTicket = FirstPromptTicket };
        }

        private static ModelDecisionResult Result(string speech) =>
            new(
                new AvatarDecision(speech, "en", "neutral", 0.2, "none", 0),
                new ModelTelemetry("test-model", 1, 0, 1, 1));
    }

    private sealed class InMemoryChatPersistence(Guid conversationId, bool failCommit = false) :
        IChatTurnRepository,
        IConversationHistoryReader
    {
        private readonly object _sync = new();
        private readonly List<ChatMessage> _history = [];
        private readonly List<BuiltContext> _builtContexts = [];

        public IReadOnlyList<BuiltContext> BuiltContexts
        {
            get
            {
                lock (_sync)
                {
                    return _builtContexts.ToArray();
                }
            }
        }

        public Task<CompletedTurnLookupResult?> TryGetCompletedTurnAsync(
            Guid turnId,
            Guid? requestedConversationId,
            string userMessage,
            CancellationToken cancellationToken) =>
            Task.FromResult<CompletedTurnLookupResult?>(null);

        public Task<IReadOnlyList<ChatMessage>?> BuildModelContextAsync(
            Guid? requestedConversationId,
            string currentUserMessage,
            CancellationToken cancellationToken)
        {
            lock (_sync)
            {
                var messages = _history
                    .Append(new ChatMessage("user", currentUserMessage))
                    .ToArray();
                _builtContexts.Add(new BuiltContext(currentUserMessage, messages));
                return Task.FromResult<IReadOnlyList<ChatMessage>?>(messages);
            }
        }

        public Task<CommitTurnResult> CommitTurnAsync(
            Guid? requestedConversationId,
            Guid turnId,
            string userMessage,
            ModelDecisionResult modelResult,
            CancellationToken cancellationToken)
        {
            if (failCommit)
            {
                throw new InvalidOperationException("Forced commit failure.");
            }

            lock (_sync)
            {
                _history.Add(new ChatMessage("user", userMessage));
                _history.Add(new ChatMessage("assistant", modelResult.Decision.Speech));
            }

            return Task.FromResult<CommitTurnResult>(new TurnCommitted(new AvatarChatResponse(
                conversationId,
                Guid.NewGuid(),
                modelResult.Decision,
                modelResult.Telemetry)));
        }
    }

    public sealed record BuiltContext(
        string CurrentUserMessage,
        IReadOnlyList<ChatMessage> Messages);
}