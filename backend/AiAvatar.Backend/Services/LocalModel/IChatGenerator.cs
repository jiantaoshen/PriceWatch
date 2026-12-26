using AiAvatar.Backend.Models;

namespace AiAvatar.Backend.Services.LocalModel;

public interface IChatGenerator
{
    Task<ChatReply> GenerateReplyAsync(
        Guid? conversationId,
        IReadOnlyList<ChatMessage> messages,
        CancellationToken cancellationToken);

    void ConfirmConversation(Guid promptCacheTicket, Guid conversationId);

    void InvalidateConversation(Guid conversationId);

    (string? ModelName, string Message) GetModelStatus();
}
