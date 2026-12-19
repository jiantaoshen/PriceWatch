using System.Text.Json;
using AiAvatar.Backend.Models;

namespace AiAvatar.Backend.Services;

public static class AvatarDecisionOutput
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static ModelDecisionResult Parse(string? content, ModelTelemetry telemetry)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return Fallback("The local model returned an empty response.", telemetry);
        }

        try
        {
            var decision = JsonSerializer.Deserialize<AvatarDecision>(content, JsonOptions);
            return new(AvatarMotionPolicy.Apply(AvatarDecisionValidator.Sanitize(decision)), telemetry);
        }
        catch (JsonException)
        {
            return Fallback("The local model answered, but its avatar-control JSON was invalid.", telemetry);
        }
    }

    private static ModelDecisionResult Fallback(string message, ModelTelemetry telemetry) =>
        new(AvatarMotionPolicy.Apply(AvatarDecisionValidator.Fallback(message)), telemetry);
}
