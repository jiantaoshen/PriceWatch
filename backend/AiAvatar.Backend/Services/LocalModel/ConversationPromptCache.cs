using LLama.Native;

namespace AiAvatar.Backend.Services.LocalModel;

// Only one native context is retained. The ticket ties the cached prompt to a committed turn.
internal sealed class ConversationPromptCache
{
    private readonly object _sync = new();
    private Entry? _entry;

    public int BeginPrompt(Guid? conversationId, ReadOnlySpan<LLamaToken> prompt)
    {
        lock (_sync)
        {
            var previous = _entry;
            _entry = null;
            if (previous is not { ConversationId: Guid cachedConversation } || cachedConversation != conversationId)
            {
                return 0;
            }

            var prefix = prompt.CommonPrefixLength(previous.Prompt);
            // Decode at least the last prompt token to obtain fresh logits for this request.
            return Math.Min(prefix, Math.Max(0, prompt.Length - 1));
        }
    }

    public Guid Stage(LLamaToken[] prompt)
    {
        lock (_sync)
        {
            var ticket = Guid.NewGuid();
            _entry = new(ticket, null, prompt);
            return ticket;
        }
    }

    public void Confirm(Guid ticket, Guid conversationId)
    {
        lock (_sync)
        {
            if (_entry is { ConversationId: null } entry && entry.Ticket == ticket)
            {
                _entry = entry with { ConversationId = conversationId };
            }
        }
    }

    public void Invalidate(Guid conversationId)
    {
        lock (_sync)
        {
            if (_entry?.ConversationId == conversationId)
            {
                _entry = null;
            }
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            _entry = null;
        }
    }

    private sealed record Entry(Guid Ticket, Guid? ConversationId, LLamaToken[] Prompt);
}
