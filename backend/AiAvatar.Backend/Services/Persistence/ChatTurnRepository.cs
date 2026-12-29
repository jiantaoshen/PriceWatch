// This repository owns the persistence consistency boundary for one completed chat turn:
// idempotency lookup, request/turn conflict detection, atomic user+assistant+telemetry commit,
// and recovery when a concurrent writer wins a uniqueness race.
using System.Text.Json;
using AiAvatar.Backend.Data;
using AiAvatar.Backend.Data.Entities;
using AiAvatar.Backend.Models;
using Microsoft.EntityFrameworkCore;

namespace AiAvatar.Backend.Services.Persistence;

public sealed record TurnCommitted(ChatResponse Response);
public sealed record ConversationNotFound(Guid ConversationId);
public sealed record ChatTurnConflict(string Message);

public union CommitTurnResult(TurnCommitted, ConversationNotFound, ChatTurnConflict);
public union CompletedTurnLookupResult(TurnCommitted, ChatTurnConflict);

public sealed class ChatTurnRepository(AvatarDbContext db) : IChatTurnRepository
{
    public async Task<CompletedTurnLookupResult?> TryGetCompletedTurnAsync(
        Guid turnId,
        Guid? requestedConversationId,
        string userMessage,
        CancellationToken cancellationToken)
    {
        var user = await db.Messages
            .AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.TurnId == turnId && item.Role == "user",
                cancellationToken);

        if (user is null)
        {
            return null;
        }

        if (CheckTurnMatchesRequest(user, requestedConversationId, userMessage) is { } conflict)
        {
            return conflict;
        }

        var assistant = await db.Messages
            .AsNoTracking()
            .Include(item => item.LlmTelemetry)
            .SingleOrDefaultAsync(
                item => item.TurnId == turnId && item.Role == "assistant",
                cancellationToken);

        // An incomplete stored turn indicates data corruption. Let the exception handler report it.
        if (assistant is null || (assistant.LlmTelemetry is null && assistant.ProductActionJson is null))
        {
            throw new InvalidOperationException(
                $"Chat turn '{turnId}' is incomplete in the local database.");
        }

        return new TurnCommitted(BuildResponse(assistant));
    }

    public async Task<CommitTurnResult> CommitTurnAsync(
        Guid? conversationId,
        Guid turnId,
        string userMessage,
        ChatReply reply,
        CancellationToken cancellationToken)
    {
        var existing = await TryGetCompletedTurnAsync(
            turnId,
            conversationId,
            userMessage,
            cancellationToken);

        if (existing is not null)
        {
            return existing switch
            {
                TurnCommitted committed => committed,
                ChatTurnConflict conflict => conflict,
            };
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var conversation = await GetOrCreateConversationForCommitAsync(
                conversationId,
                userMessage,
                cancellationToken);

            // Roll back before returning the expected ConversationNotFound result.
            if (conversation is null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return new ConversationNotFound(conversationId!.Value);
            }

            var now = DateTime.UtcNow;

            var user = new MessageEntity
            {
                ConversationId = conversation.Id,
                TurnId = turnId,
                Role = "user",
                Content = userMessage.Trim(),
                CreatedAtUtc = now,
            };

            var assistant = new MessageEntity
            {
                ConversationId = conversation.Id,
                TurnId = turnId,
                Role = "assistant",
                Content = reply.Content.Trim(),
                ProductActionJson = reply.ProductAction is null
                    ? null
                    : JsonSerializer.Serialize(reply.ProductAction),
                CreatedAtUtc = now.AddTicks(1),
            };

            conversation.UpdatedAtUtc = assistant.CreatedAtUtc;
            db.Messages.AddRange(user, assistant);

            if (reply.Telemetry is { } telemetry)
            {
                db.LlmTelemetry.Add(new LlmTelemetryEntity
                {
                    MessageId = assistant.Id,
                    Message = assistant,
                    Model = telemetry.Model,
                    TotalDurationMs = telemetry.TotalDurationMs,
                    LoadDurationMs = telemetry.LoadDurationMs,
                    PromptTokens = telemetry.PromptTokens,
                    OutputTokens = telemetry.OutputTokens,
                    CreatedAtUtc = assistant.CreatedAtUtc,
                });
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new TurnCommitted(new ChatResponse(
                conversation.Id,
                assistant.Id,
                assistant.Content,
                reply.Telemetry,
                reply.ProductAction));
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();

            var winner = await TryGetCompletedTurnAsync(
                turnId,
                conversationId,
                userMessage,
                cancellationToken);

            if (winner is not null)
            {
                return winner switch
                {
                    TurnCommitted committed => committed,
                    ChatTurnConflict conflict => conflict,
                };
            }

            throw;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private async Task<ConversationEntity?> GetOrCreateConversationForCommitAsync(
        Guid? conversationId,
        string firstUserMessage,
        CancellationToken cancellationToken)
    {
        if (conversationId is Guid existingId)
        {
            return await db.Conversations.FindAsync(
                [existingId],
                cancellationToken);
        }

        var now = DateTime.UtcNow;
        var conversation = new ConversationEntity
        {
            Title = ConversationTitlePolicy.FromFirstUserMessage(firstUserMessage),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };

        db.Conversations.Add(conversation);
        return conversation;
    }

    private static ChatTurnConflict? CheckTurnMatchesRequest(
        MessageEntity user,
        Guid? requestedConversationId,
        string userMessage)
    {
        if (requestedConversationId is Guid requested &&
            requested != user.ConversationId)
        {
            return new ChatTurnConflict(
                $"TurnId '{user.TurnId}' already belongs to conversation '{user.ConversationId}'.");
        }

        if (!string.Equals(user.Content, userMessage.Trim(), StringComparison.Ordinal))
        {
            return new ChatTurnConflict(
                $"TurnId '{user.TurnId}' was already used for a different message.");
        }

        return null;
    }

    private static ChatResponse BuildResponse(MessageEntity assistant)
    {
        var telemetry = assistant.LlmTelemetry;

        return new ChatResponse(
            assistant.ConversationId,
            assistant.Id,
            assistant.Content,
            telemetry is null ? null : new ModelTelemetry(
                telemetry.Model,
                telemetry.TotalDurationMs,
                telemetry.LoadDurationMs,
                telemetry.PromptTokens,
                telemetry.OutputTokens),
            ProductAction.Read(assistant.ProductActionJson));
    }
}
