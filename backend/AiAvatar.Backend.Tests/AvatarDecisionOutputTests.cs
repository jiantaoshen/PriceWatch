using System.Text.Json;
using AiAvatar.Backend.Models;
using AiAvatar.Backend.Services;

namespace AiAvatar.Backend.Tests;

public sealed class AvatarDecisionOutputTests
{
    [Fact]
    public void Parse_ValidStructuredDecisionSanitizesAndPreservesTelemetry()
    {
        var decisionJson = JsonSerializer.Serialize(new
        {
            speech = "  hello  ",
            language = "EN-US",
            emotion = "HAPPY",
            emotionIntensity = 0.7,
            gesture = "nod",
            gestureIntensity = 0.2,
        });
        var telemetry = new ModelTelemetry("test-model", 1.2, 0.5, 12, 7);
        var result = AvatarDecisionOutput.Parse(decisionJson, telemetry);

        Assert.Equal("hello", result.Decision.Speech);
        Assert.Equal("en", result.Decision.Language);
        Assert.Equal("happy", result.Decision.Emotion);
        Assert.Equal("nod", result.Decision.Gesture);
        Assert.Equal(0.2, result.Decision.GestureIntensity);
        Assert.Equal(telemetry, result.Telemetry);
    }

    [Fact]
    public void Parse_InvalidAvatarJsonReturnsSafeFallbackAndPreservesTelemetry()
    {
        var telemetry = new ModelTelemetry("configured-model", 2.0, null, null, null);
        var result = AvatarDecisionOutput.Parse("not-json", telemetry);

        Assert.True(result.Decision.Speech.Contains("avatar-control JSON was invalid", StringComparison.Ordinal));
        Assert.Equal("en", result.Decision.Language);
        Assert.Equal("confused", result.Decision.Emotion);
        Assert.Equal("none", result.Decision.Gesture);
        Assert.Equal(telemetry, result.Telemetry);
    }

    [Fact]
    public void Parse_EmptyContentReturnsSafeFallback()
    {
        var result = AvatarDecisionOutput.Parse("   ", new ModelTelemetry("test-model", null, null, null, null));

        Assert.True(result.Decision.Speech.Contains("empty response", StringComparison.Ordinal));
        Assert.Equal("confused", result.Decision.Emotion);
    }
}
