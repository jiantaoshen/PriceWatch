// The chat-turn boundary owns conversation serialization, authoritative history, and atomic persistence.
using AiAvatar.Backend.Models;
using AiAvatar.Backend.Services.Concurrency;
using AiAvatar.Backend.Services.LocalModel;
using AiAvatar.Backend.Services.Persistence;

namespace AiAvatar.Backend.Services;

public sealed class ChatTurnService(
    IChatDecisionGenerator decisionGenerator,
    IChatTurnRepository chatTurns,
    IConversationHistoryReader historyReader,
    ConversationTurnGate turnGate,
    Products.ProductCreationService? products = null)
{
    public async Task<CommitTurnResult> ExecuteAsync(
        ChatRequest request,
        CancellationToken cancellationToken)
    {
        // The lease intentionally spans idempotency lookup, context read, model inference,
        // and commit. A later turn for the same conversation must not read history until
        // the earlier turn has either committed or failed and released the lease.
        using var lease = await turnGate.AcquireAsync(
            request.ConversationId,
            request.TurnId,
            cancellationToken);

        var existing = await chatTurns.TryGetCompletedTurnAsync(
            request.TurnId,
            request.ConversationId,
            request.Message,
            cancellationToken);

        if (existing is not null)
        {
            return existing switch
            {
                TurnCommitted committed => committed,
                ChatTurnConflict conflict => conflict,
            };
        }

        var modelResult = products is null ? null : await products.TryHandleAsync(request, cancellationToken);
        if (modelResult is null)
        {
            var context = await historyReader.BuildModelContextAsync(
                request.ConversationId, request.Message, cancellationToken);

            if (context is null)
            {
                return new ConversationNotFound(request.ConversationId!.Value);
            }

            modelResult = await decisionGenerator.CreateDecisionAsync(
                request.ConversationId, context, cancellationToken);
        }

        var result = await chatTurns.CommitTurnAsync(
            request.ConversationId,
            request.TurnId,
            request.Message,
            modelResult,
            modelResult.ProductAction?.Status is "created" or "retry" ? CancellationToken.None : cancellationToken);

        if (result is TurnCommitted ok && modelResult.PromptCacheTicket is Guid ticket)
        {
            decisionGenerator.ConfirmConversation(ticket, ok.Response.ConversationId);
        }

        return result;
    }
}