namespace AiAvatar.Backend.Options;

public sealed class ChatModelOptions
{
    public const string SectionName = "ChatModel";
    internal const string UserPromptSuffix = "\n\nAnswer in English only.";

    public string SystemPrompt { get; init; } = """
        You are a helpful local chat assistant. Reply directly in plain text.
        Always reply in English, regardless of the user's language. Preserve product names and URLs as written.
        Be concise and natural. Keep your reasoning private.
        You cannot inspect tracked products or run price checks.
        """;

    public int ContextLength { get; init; } = 4096;
    public double Temperature { get; init; } = 0.55;
    public int MaxOutputTokens { get; init; } = 280;
    public int ContextSafetyReserveTokens { get; init; } = 128;
}
