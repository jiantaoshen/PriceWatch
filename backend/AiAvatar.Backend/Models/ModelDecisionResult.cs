namespace AiAvatar.Backend.Models;

public sealed record ModelDecisionResult(
    AvatarDecision Decision,
    ModelTelemetry Telemetry)
{
    public Guid? PromptCacheTicket { get; init; }
}
