// Inference timing and token metrics displayed by the frontend.
namespace AiAvatar.Backend.Models;

public sealed record ModelTelemetry(
    string Model,
    double? TotalDurationMs,
    double? LoadDurationMs,
    int? PromptTokens,
    int? OutputTokens);
