using AiAvatar.Backend.Data;
using AiAvatar.Backend.Services.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AiAvatar.Backend.Tests;

public sealed class ChatDatabaseCompatibilityTests
{
    [Fact]
    public async Task MigrateAsync_PreservesLegacyTurnsAndAllowsTextOnlyReplies()
    {
        var token = TestContext.Current.CancellationToken;
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(token);
        await using var db = new AvatarDbContext(new DbContextOptionsBuilder<AvatarDbContext>()
            .UseSqlite(connection).Options);

        await db.Database.MigrateAsync("20261219182107_InitialChatDatabase", token);
        var conversationId = Guid.NewGuid();
        var turnId = Guid.NewGuid();
        var assistantId = Guid.NewGuid();
        var started = DateTime.UtcNow.AddDays(-1);
        var replied = started.AddSeconds(1);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO Conversations (Id, Title, CreatedAtUtc, UpdatedAtUtc)
            VALUES ({conversationId}, 'Legacy chat', {started}, {replied});
            INSERT INTO Messages (Id, ConversationId, TurnId, Role, Content, CreatedAtUtc)
            VALUES ({Guid.NewGuid()}, {conversationId}, {turnId}, 'user', 'hello', {started});
            INSERT INTO Messages (Id, ConversationId, TurnId, Role, Content, CreatedAtUtc,
                Language, Emotion, EmotionIntensity, Gesture, GestureIntensity)
            VALUES ({assistantId}, {conversationId}, {turnId}, 'assistant', 'old reply', {replied},
                'en', 'happy', 0.6, 'nod', 0.2);
            INSERT INTO LlmTelemetry (Id, MessageId, Model, CreatedAtUtc)
            VALUES ({Guid.NewGuid()}, {assistantId}, 'old-model', {replied});
            """, token);

        Assert.False(db.Database.HasPendingModelChanges());
        await db.Database.MigrateAsync(token);
        var repository = new ChatTurnRepository(db);
        var retry = await repository.TryGetCompletedTurnAsync(turnId, conversationId, "hello", token);
        var original = Assert.IsType<TurnCommitted>(retry?.Value).Response;
        Assert.Equal(assistantId, original.AssistantMessageId);
        Assert.Equal("old reply", original.Content);
        Assert.Equal("old-model", original.Telemetry?.Model);

        var nextTurnId = Guid.NewGuid();
        var result = await repository.CommitTurnAsync(
            conversationId, nextTurnId, "another question", PersistenceTestFixture.Result("new reply"), token);
        Assert.IsType<TurnCommitted>(result.Value);
        var snapshot = await new ConversationArchiveReader(db).GetAsync(conversationId, token);
        Assert.NotNull(snapshot);
        Assert.Equal(["hello", "old reply", "another question", "new reply"],
            snapshot.Messages.Select(message => message.Content));

        Assert.Equal(assistantId, await db.Database.SqlQuery<Guid>($"""
            SELECT Id AS Value FROM Messages
            WHERE Language = 'en' AND Emotion = 'happy' AND EmotionIntensity = 0.6
                AND Gesture = 'nod' AND GestureIntensity = 0.2
            """).SingleAsync(token));
        Assert.Equal(2, await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS Value FROM Messages
            WHERE TurnId = {nextTurnId} AND Language IS NULL AND Emotion IS NULL
                AND EmotionIntensity IS NULL AND Gesture IS NULL AND GestureIntensity IS NULL
            """).SingleAsync(token));
    }
}
