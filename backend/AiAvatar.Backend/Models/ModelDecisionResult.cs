namespace AiAvatar.Backend.Models;

public sealed record ModelDecisionResult(
    AvatarDecision Decision,
    ModelTelemetry? Telemetry,
    ProductAction? ProductAction = null)
{
    public Guid? PromptCacheTicket { get; init; }
}
