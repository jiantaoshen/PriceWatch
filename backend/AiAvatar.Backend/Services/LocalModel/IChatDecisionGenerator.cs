using AiAvatar.Backend.Models;

namespace AiAvatar.Backend.Services.LocalModel;

public interface IChatDecisionGenerator
{
    Task<ModelDecisionResult> CreateDecisionAsync(
        Guid? conversationId,
        IReadOnlyList<ChatMessage> messages,
        CancellationToken cancellationToken);

    void ConfirmConversation(Guid promptCacheTicket, Guid conversationId);

    void InvalidateConversation(Guid conversationId);

    (string? ModelName, string Message) GetModelStatus();
}
