namespace AiAvatar.Backend.Options;

public sealed class LLamaSharpOptions
{
    public const string SectionName = "LLamaSharp";

    public string ModelPath { get; init; } = "../../tools/llm/models/qwen3-4b-instruct-2507-q4_k_m.gguf";
}
