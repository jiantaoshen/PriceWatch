// This endpoint group validates one idempotent chat turn and delegates backend-owned history plus atomic persistence to ChatTurnService.
using AiAvatar.Backend.Models;
using AiAvatar.Backend.Services;
using AiAvatar.Backend.Services.Concurrency;
using AiAvatar.Backend.Services.LocalModel;
using AiAvatar.Backend.Services.Persistence;

namespace AiAvatar.Backend.Endpoints;

public static class ChatEndpoints
{
    public static IEndpointRouteBuilder MapChatEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/chat", async (
            ChatRequest request,
            ChatTurnService chatTurnService,
            ConversationContextPolicy contextPolicy,
            CancellationToken cancellationToken) =>
        {
            var validationError = ChatRequestValidator.Validate(request, contextPolicy);
            if (validationError is not null)
            {
                return Results.BadRequest(new { error = validationError });
            }

            var result = await chatTurnService.ExecuteAsync(
                request,
                cancellationToken);

            return result switch
            {
                TurnCommitted committed => Results.Ok(committed.Response),
                ConversationNotFound missing => Results.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Resource not found",
                    detail: $"Conversation '{missing.ConversationId}' was not found in the local database."),
                ChatTurnConflict conflict => Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Chat turn conflict",
                    detail: conflict.Message),
            };
        });

        endpoints.MapGet("/api/conversations", async (
            int? page,
            ConversationArchiveReader archiveReader,
            CancellationToken cancellationToken) =>
        {
            if (page is < 1 or > ConversationArchiveReader.MaxPage)
                return Results.BadRequest(new { error = "Invalid conversation page." });

            var conversations = await archiveReader.ListAsync(page ?? 1, cancellationToken);
            return Results.Ok(conversations);
        });

        endpoints.MapGet("/api/conversations/{conversationId:guid}", async (
            Guid conversationId,
            ConversationArchiveReader archiveReader,
            CancellationToken cancellationToken) =>
        {
            var conversation = await archiveReader.GetAsync(
                conversationId,
                cancellationToken);

            return conversation is null
                ? Results.NotFound()
                : Results.Ok(conversation);
        });

        endpoints.MapDelete("/api/conversations/{conversationId:guid}", async (
            Guid conversationId,
            ConversationArchiveReader archiveReader,
            ConversationTurnGate turnGate,
            IChatGenerator generator,
            CancellationToken cancellationToken) =>
        {
            using var lease = await turnGate.AcquireAsync(
                conversationId,
                Guid.NewGuid(),
                cancellationToken);

            var deleted = await archiveReader.DeleteAsync(conversationId, cancellationToken);
            if (!deleted)
            {
                return Results.NotFound();
            }

            generator.InvalidateConversation(conversationId);
            return Results.NoContent();
        });

        return endpoints;
    }
}
