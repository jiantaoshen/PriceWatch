using AiAvatar.Backend.Models;

namespace AiAvatar.Backend.Tests;

public sealed class ChatReplyTests
{
    private static readonly ModelTelemetry Telemetry = new("test-model", 1.2, 0.5, 12, 7);

    [Theory]
    [InlineData("Hello!\nHow can I help?")]
    [InlineData("{\"ok\":1} More text")]
    [InlineData("if (ready) {\n    run();\n}")]
    public void FromModel_PreservesTextAndGenerationMetadata(string content)
    {
        var ticket = Guid.NewGuid();

        var reply = ChatReply.FromModel($"  {content}\r\n", Telemetry, ticket);

        Assert.Equal(content, reply.Content);
        Assert.Equal(Telemetry, reply.Telemetry);
        Assert.Equal(ticket, reply.PromptCacheTicket);
        Assert.Null(reply.ProductAction);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t\r\n")]
    public void FromModel_EmptyOutputKeepsTelemetryWithoutConfirmingAPrompt(string? text)
    {
        var reply = ChatReply.FromModel(text, Telemetry, Guid.NewGuid());

        Assert.Contains("empty response", reply.Content);
        Assert.Equal(Telemetry, reply.Telemetry);
        Assert.Null(reply.PromptCacheTicket);
    }

    [Fact]
    public void FromModel_TruncatesOnlyWhenOverLimitAndKeepsSurrogatePairsIntact()
    {
        var prefix = new string('a', 1_199);
        var atLimit = prefix + "b";

        Assert.Equal(atLimit, ChatReply.FromModel(atLimit, Telemetry, null).Content);
        Assert.Equal(atLimit + "…", ChatReply.FromModel(atLimit + "c", Telemetry, null).Content);
        Assert.Equal(prefix + "…", ChatReply.FromModel(prefix + "🌍", Telemetry, null).Content);
    }
}
