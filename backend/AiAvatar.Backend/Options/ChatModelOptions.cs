namespace AiAvatar.Backend.Options;

public sealed class ChatModelOptions
{
    public const string SectionName = "ChatModel";

    public string SystemPrompt { get; init; } = """
        You are a helpful local chat assistant. Reply directly in plain text.
        Use the language of the user's latest message unless they ask for another language.
        Be concise and natural. Keep your reasoning private.
        You cannot inspect tracked products or run price checks.
        """;

    public int ContextLength { get; init; } = 4096;
    public double Temperature { get; init; } = 0.55;
    public int MaxOutputTokens { get; init; } = 280;
    public int ContextSafetyReserveTokens { get; init; } = 128;
}
