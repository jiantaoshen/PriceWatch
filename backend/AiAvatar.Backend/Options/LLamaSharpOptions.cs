namespace AiAvatar.Backend.Options;

public sealed class LLamaSharpOptions
{
    public const string SectionName = "LLamaSharp";

    public string ModelPath { get; init; } = "../../tools/llm/Qwen3.5-4B-Q4_K_M.gguf";
    public bool EnableThinking { get; init; }
}
