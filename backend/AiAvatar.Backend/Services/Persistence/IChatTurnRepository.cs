// This interface owns completed-turn idempotency lookup and atomic chat-turn persistence.
using AiAvatar.Backend.Models;

namespace AiAvatar.Backend.Services.Persistence;

public interface IChatTurnRepository
{
    Task<CompletedTurnLookupResult?> TryGetCompletedTurnAsync(
        Guid turnId,
        Guid? requestedConversationId,
        string userMessage,
        CancellationToken cancellationToken);

    Task<CommitTurnResult> CommitTurnAsync(
        Guid? conversationId,
        Guid turnId,
        string userMessage,
        ModelDecisionResult modelResult,
        CancellationToken cancellationToken);
}
