using AiAvatar.Backend.Services.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AiAvatar.Backend.Tests;

public sealed class ChatTurnRepositoryTests
{
    [Fact]
    public async Task CommitTurnAsync_RollsBackConversationMessagesAndTelemetryWhenSaveFails()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await PersistenceTestFixture.CreateAsync(cancellationToken);
        await fixture.Db.Database.ExecuteSqlRawAsync(
            """
            CREATE TRIGGER FailLlmTelemetryInsert
            BEFORE INSERT ON LlmTelemetry
            BEGIN
                SELECT RAISE(ABORT, 'forced telemetry failure');
            END;
            """,
            Array.Empty<object>(),
            cancellationToken);
        var repository = new ChatTurnRepository(fixture.Db);

        await Assert.ThrowsAsync<DbUpdateException>(() => repository.CommitTurnAsync(
            conversationId: null,
            turnId: Guid.NewGuid(),
            userMessage: "hello",
            reply: PersistenceTestFixture.Result("assistant"),
            cancellationToken));

        Assert.Equal(0, await fixture.Db.Conversations.CountAsync(cancellationToken));
        Assert.Equal(0, await fixture.Db.Messages.CountAsync(cancellationToken));
        Assert.Equal(0, await fixture.Db.LlmTelemetry.CountAsync(cancellationToken));
    }

    [Fact]
    public async Task CommitTurnAsync_SameTurnRetryReturnsOriginalResultWithoutDuplicates()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await PersistenceTestFixture.CreateAsync(cancellationToken);
        var repository = new ChatTurnRepository(fixture.Db);
        var turnId = Guid.NewGuid();
        var firstResult = await repository.CommitTurnAsync(
            null,
            turnId,
            "hello",
            PersistenceTestFixture.Result("  First reply  "),
            cancellationToken);

        var first = Assert.IsType<TurnCommitted>(firstResult.Value).Response;

        var retryResult = await repository.CommitTurnAsync(
            null,
            turnId,
            "hello",
            PersistenceTestFixture.Result("different answer that must not win"),
            cancellationToken);

        var retry = Assert.IsType<TurnCommitted>(retryResult.Value).Response;
        Assert.Equal(first, retry);
        Assert.Equal("First reply", retry.Content);
        Assert.Equal("test-model", retry.Telemetry?.Model);

        var archive = new ConversationArchiveReader(fixture.Db);
        var snapshot = await archive.GetAsync(first.ConversationId, cancellationToken);
        Assert.NotNull(snapshot);
        var assistant = Assert.Single(snapshot.Messages, item => item.Role == "assistant");
        Assert.Equal(retry.Content, assistant.Content);
        Assert.Equal("test-model", assistant.ModelName);

        Assert.Equal(1, await fixture.Db.Conversations.CountAsync(cancellationToken));
        Assert.Equal(2, await fixture.Db.Messages.CountAsync(cancellationToken));
        Assert.Equal(1, await fixture.Db.LlmTelemetry.CountAsync(cancellationToken));
    }

    [Fact]
    public async Task TryGetCompletedTurnAsync_ReusingTurnIdForDifferentMessageIsConflict()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await PersistenceTestFixture.CreateAsync(cancellationToken);
        var repository = new ChatTurnRepository(fixture.Db);
        var turnId = Guid.NewGuid();
        var original = await repository.CommitTurnAsync(
            null,
            turnId,
            "original",
            PersistenceTestFixture.Result("answer"),
            cancellationToken);
        Assert.IsType<TurnCommitted>(original.Value);

        var result = await repository.TryGetCompletedTurnAsync(
            turnId,
            requestedConversationId: null,
            userMessage: "different",
            cancellationToken);

        Assert.IsType<ChatTurnConflict>(result?.Value);
    }

    [Fact]
    public async Task CommitTurnAsync_MissingConversationReturnsNotFoundWithoutWriting()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await PersistenceTestFixture.CreateAsync(cancellationToken);
        var repository = new ChatTurnRepository(fixture.Db);
        var conversationId = Guid.NewGuid();

        var result = await repository.CommitTurnAsync(
            conversationId,
            Guid.NewGuid(),
            "hello",
            PersistenceTestFixture.Result("answer"),
            cancellationToken);

        var missing = Assert.IsType<ConversationNotFound>(result.Value);
        Assert.Equal(conversationId, missing.ConversationId);
        Assert.False(await fixture.Db.Conversations.AnyAsync(cancellationToken));
        Assert.False(await fixture.Db.Messages.AnyAsync(cancellationToken));
        Assert.False(await fixture.Db.LlmTelemetry.AnyAsync(cancellationToken));
    }
}
