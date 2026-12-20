namespace AiAvatar.Backend.Models;

public sealed record AvatarChatResponse(
    Guid ConversationId,
    Guid AssistantMessageId,
    AvatarDecision Decision,
    ModelTelemetry? Telemetry,
    ProductAction? ProductAction = null);
