namespace AiAvatar.Backend.Models;

public sealed record ChatResponse(
    Guid ConversationId,
    Guid AssistantMessageId,
    string Content,
    ModelTelemetry? Telemetry,
    ProductAction? ProductAction = null);
