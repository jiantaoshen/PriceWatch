using AiAvatar.Backend.Options;
using AiAvatar.Backend.Services.LocalModel;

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
}
