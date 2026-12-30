using AiAvatar.Backend.Options;
using AiAvatar.Backend.Services.LocalModel;
using LLama.Native;

namespace AiAvatar.Backend.Tests;

public sealed class ChatPromptTests
{
    private const string Assistant = "<|im_start|>assistant\n";
    private const string EmptyThinking = "<think>\n\n</think>\n\n";

    [Fact]
    public void DefaultModelPathPointsToQwen35_4B()
    {
        Assert.Equal("../../tools/llm/Qwen3.5-4B-Q4_K_M.gguf", new LLamaSharpOptions().ModelPath);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<think>\n")]
    [InlineData(EmptyThinking)]
    public void Qwen35ClosesThinkingOnceByDefault(string suffix)
    {
        const string history = Assistant + "Previous reply<|im_end|>\n<|im_start|>user\nHello<|im_end|>\n";
        var prompt = LLamaSharpChatGenerator.ApplyThinkingMode(
            history + Assistant + suffix, "qwen35", new LLamaSharpOptions().EnableThinking);

        Assert.Equal(history + Assistant + EmptyThinking, prompt);
    }

    [Theory]
    [InlineData("other", false)]
    [InlineData(null, false)]
    [InlineData("qwen35", true)]
    public void OtherArchitecturesAndExplicitThinkingPreserveTheTemplate(string? architecture, bool enabled)
    {
        Assert.Equal(Assistant, LLamaSharpChatGenerator.ApplyThinkingMode(Assistant, architecture, enabled));
    }

    [Fact]
    public void FixedRoutePrefixEndsBeforeTheUserMessage()
    {
        const string prefix = "<|im_start|>system\nClassify the request.<|im_end|>\n";
        const string prompt = prefix + "<|im_start|>user\nDelete my shoes.<|im_end|>\n" + Assistant;

        Assert.Equal(prefix, LLamaSharpChatGenerator.GetFixedRoutePrefix(prompt));
        Assert.Null(LLamaSharpChatGenerator.GetFixedRoutePrefix("<|im_start|>user\nFirst turn"));
        Assert.Null(LLamaSharpChatGenerator.GetFixedRoutePrefix(prefix));
    }

    [Fact]
    public void RouteCheckpointUsesOnlyMatchingFixedTokensAndPreservesBatchBoundaries()
    {
        var fixedTokens = Tokens(1, 2, 3, 4, 5);
        Assert.Equal(4, LLamaSharpChatGenerator.RoutePrefixCheckpoint(fixedTokens, Tokens(1, 2, 3, 4, 5, 6), 2));
        Assert.Equal(2, LLamaSharpChatGenerator.RoutePrefixCheckpoint(fixedTokens, Tokens(1, 2, 9, 4, 5, 6), 2));
        Assert.Equal(0, LLamaSharpChatGenerator.RoutePrefixCheckpoint(fixedTokens, Tokens(9, 2, 3, 4), 2));
        Assert.Equal(2, LLamaSharpChatGenerator.RoutePrefixCheckpoint(fixedTokens, Tokens(1, 2, 3), 8));
    }

    private static LLamaToken[] Tokens(params int[] values) =>
        values.Select(value => (LLamaToken)value).ToArray();
}
