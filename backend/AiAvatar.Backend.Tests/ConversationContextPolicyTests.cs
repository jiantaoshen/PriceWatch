using AiAvatar.Backend.Models;
using AiAvatar.Backend.Options;
using AiAvatar.Backend.Services;
using AiAvatar.Backend.Services.LocalModel;

namespace AiAvatar.Backend.Tests;

public sealed class ConversationContextPolicyTests
{
    [Fact]
    public void SystemPromptBudget_UsesConfiguredPromptIncludingMultibyteText()
    {
        var options = new ChatModelOptions { SystemPrompt = "Be brief — use € for prices." };
        var policy = new ConversationContextPolicy(Microsoft.Extensions.Options.Options.Create(options));

        Assert.Equal(System.Text.Encoding.UTF8.GetByteCount(options.SystemPrompt)
            + ConversationContextPolicy.MessageFramingReserveTokens, policy.SystemPromptTokenEstimate);
    }

    [Fact]
    public void OnlyUserMessagesReserveSpaceForTheEnglishReplyInstruction()
    {
        var policy = CreatePolicy();
        var userCost = policy.EstimateMessageTokens(new("user", "hello"));
        var assistantCost = policy.EstimateMessageTokens(new("assistant", "hello"));
        Assert.Equal(System.Text.Encoding.UTF8.GetByteCount(ChatModelOptions.UserPromptSuffix), userCost - assistantCost);
        Assert.Equal(policy.ConversationMessageBudgetTokens - userCost, policy.GetHistoryBudgetTokens("hello"));
    }

    [Fact]
    public void CurrentUserBudget_RejectsLargeMultibyteMessageBeforeHistorySelection()
    {
        var policy = CreatePolicy();
        var request = new ChatRequest(
            ConversationId: null,
            TurnId: Guid.NewGuid(),
            Message: new string('€', 2_000));

        // The old fixed 4,000-character rule alone would accept this request.
        Assert.Null(ChatRequestValidator.Validate(request));

        var error = ChatRequestValidator.Validate(request, policy);

        Assert.NotNull(error);
        Assert.Contains("context window", error, StringComparison.OrdinalIgnoreCase);
        Assert.False(policy.CanFitCurrentUserMessage(request.Message));
    }

    [Fact]
    public void FitsConfiguredContext_AccountsForSystemPromptOutputAndSafetyReserve()
    {
        var policy = CreatePolicy();
        IReadOnlyList<ChatMessage> context =
        [
            new("user", "hello"),
            new("assistant", "hi"),
            new("user", "current"),
        ];

        Assert.True(policy.FitsConfiguredContext(context));
        Assert.True(policy.SystemPromptTokenEstimate > 0);
        Assert.Equal(280, policy.MaxOutputTokens);
        Assert.Equal(128, policy.ContextSafetyReserveTokens);
        Assert.True(
            policy.EstimateInputTokens(context) + policy.MaxOutputTokens <= policy.ContextLength);
    }

    private static ConversationContextPolicy CreatePolicy() =>
        new(
            Microsoft.Extensions.Options.Options.Create(new ChatModelOptions
            {
                ContextLength = 4096,
                MaxOutputTokens = 280,
                ContextSafetyReserveTokens = 128,
            }));
}
