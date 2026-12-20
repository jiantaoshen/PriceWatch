using AiAvatar.Backend.Services.LocalModel;
using LLama.Native;

namespace AiAvatar.Backend.Tests;

public sealed class ConversationPromptCacheTests
{
    [Fact]
    public void BeginPrompt_UsesOnlyTheUnchangedPrefixOfACommittedPrompt()
    {
        var cache = new ConversationPromptCache();
        var conversation = Guid.NewGuid();
        cache.Confirm(cache.Stage(Tokens(1, 2, 3, 4, 5)), conversation);

        Assert.Equal(2, cache.BeginPrompt(conversation, Tokens(1, 2, 9, 4, 5)));
        Assert.Equal(0, cache.BeginPrompt(conversation, Tokens(1, 2, 3, 4, 5)));
    }

    [Fact]
    public void BeginPrompt_RedecodesLastTokenWhenBudgetTruncatesHistory()
    {
        var cache = new ConversationPromptCache();
        var conversation = Guid.NewGuid();
        cache.Confirm(cache.Stage(Tokens(1, 2, 3, 4)), conversation);

        Assert.Equal(2, cache.BeginPrompt(conversation, Tokens(1, 2, 3)));
    }

    [Fact]
    public void BeginPrompt_IsolatesNewOtherAndDeletedConversations()
    {
        var cache = new ConversationPromptCache();
        var conversation = Guid.NewGuid();
        var prompt = Tokens(1, 2, 3);
        cache.Confirm(cache.Stage(prompt), conversation);
        Assert.Equal(0, cache.BeginPrompt(Guid.NewGuid(), prompt));

        cache.Confirm(cache.Stage(prompt), conversation);
        Assert.Equal(0, cache.BeginPrompt(null, prompt));

        cache.Confirm(cache.Stage(prompt), conversation);
        cache.Invalidate(conversation);
        Assert.Equal(0, cache.BeginPrompt(conversation, prompt));
    }

    [Fact]
    public void Confirm_IgnoresStaleTicketsAndCannotReassignAConfirmedPrompt()
    {
        var cache = new ConversationPromptCache();
        var conversation = Guid.NewGuid();
        var prompt = Tokens(1, 2, 3);
        var obsolete = cache.Stage(prompt);
        cache.Stage(prompt);
        cache.Confirm(obsolete, conversation);
        Assert.Equal(0, cache.BeginPrompt(conversation, prompt));

        var ticket = cache.Stage(prompt);
        cache.Confirm(ticket, conversation);
        cache.Confirm(ticket, Guid.NewGuid());
        Assert.Equal(2, cache.BeginPrompt(conversation, prompt));
    }

    private static LLamaToken[] Tokens(params int[] values) =>
        values.Select(value => (LLamaToken)value).ToArray();
}
