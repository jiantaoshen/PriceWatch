// This service exposes and deletes persisted SQLite conversations for the browser archive without leaking telemetry or other developer-only data.
using AiAvatar.Backend.Data;
using AiAvatar.Backend.Models;
using Microsoft.EntityFrameworkCore;

namespace AiAvatar.Backend.Services.Persistence;

public sealed class ConversationArchiveReader(AvatarDbContext db)
{
    private const int PageSize = 30;
    public const int MaxPage = int.MaxValue / PageSize + 1;

    public async Task<ConversationArchivePage> ListAsync(int page, CancellationToken cancellationToken)
    {
        var items = await db.Conversations
            .AsNoTracking()
            .OrderByDescending(item => item.UpdatedAtUtc)
            .ThenByDescending(item => item.CreatedAtUtc)
            .ThenByDescending(item => item.Id)
            .Skip(checked((page - 1) * PageSize))
            .Take(PageSize + 1)
            .Select(item => new ConversationArchiveItem(
                item.Id,
                item.Title,
                item.CreatedAtUtc,
                item.UpdatedAtUtc,
                item.Messages.Count(message =>
                    message.Role == "user" || message.Role == "assistant")))
            .ToListAsync(cancellationToken);

        var hasNext = items.Count > PageSize;
        if (hasNext) items.RemoveAt(PageSize);
        return new ConversationArchivePage(page, items, hasNext);
    }

    public async Task<bool> DeleteAsync(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var conversation = await db.Conversations
            .SingleOrDefaultAsync(item => item.Id == conversationId, cancellationToken);

        if (conversation is null)
        {
            return false;
        }

        db.Conversations.Remove(conversation);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<ConversationSnapshot?> GetAsync(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var conversation = await db.Conversations
            .AsNoTracking()
            .Where(item => item.Id == conversationId)
            .Select(item => new
            {
                item.Id,
                item.Title,
                item.CreatedAtUtc,
                item.UpdatedAtUtc,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (conversation is null)
        {
            return null;
        }

        var messages = await db.Messages
            .AsNoTracking()
            .Where(item =>
                item.ConversationId == conversationId &&
                (item.Role == "user" || item.Role == "assistant"))
            .OrderBy(item => item.CreatedAtUtc)
            .ThenBy(item => item.Id)
            .Select(item => new ChatMessage(
                item.Role,
                item.Content,
                item.LlmTelemetry == null ? null : item.LlmTelemetry.Model,
                ProductAction.Read(item.ProductActionJson)))
            .ToListAsync(cancellationToken);

        return new ConversationSnapshot(
            conversation.Id,
            conversation.Title,
            conversation.CreatedAtUtc,
            conversation.UpdatedAtUtc,
            messages);
    }
}
