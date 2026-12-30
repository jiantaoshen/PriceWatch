namespace AiAvatar.Backend.Options;

public sealed class LLamaSharpOptions
{
    public const string SectionName = "LLamaSharp";

    public string ModelPath { get; init; } = "../../tools/llm/qwen3-4b-instruct-2507-q4_K_M.gguf";
    public bool EnableThinking { get; init; }
}
