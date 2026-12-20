namespace AiAvatar.Backend.Options;

public sealed class ChatModelOptions
{
    public const string SectionName = "ChatModel";

    public int ContextLength { get; init; } = 4096;
    public double Temperature { get; init; } = 0.55;
    public int MaxOutputTokens { get; init; } = 280;
    public int ContextSafetyReserveTokens { get; init; } = 128;
}
