namespace AiAvatar.Backend.Models;

public sealed record ChatReply(
    string Content,
    ModelTelemetry? Telemetry,
    ProductAction? ProductAction = null)
{
    public Guid? PromptCacheTicket { get; init; }
    internal bool ProductSubmissionAttempted { get; init; }

    internal static ChatReply FromModel(string? text, ModelTelemetry telemetry, Guid? promptCacheTicket)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new("The local model returned an empty response.", telemetry);
        }

        const int maxLength = 1_200;
        var content = text.Trim();
        if (content.Length > maxLength)
        {
            var end = char.IsHighSurrogate(content[maxLength - 1]) ? maxLength - 1 : maxLength;
            content = content[..end].TrimEnd() + "…";
        }

        return new(content, telemetry) { PromptCacheTicket = promptCacheTicket };
    }
}
