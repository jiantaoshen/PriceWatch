using System.Text.Json;

namespace AiAvatar.Backend.Models;

// The last assistant message is the authority for a conversation's pending draft.
// Older messages retain their own previews, but can never authorize a write.
public sealed record ProductAction(string Status, ProductDraft? Draft = null, string? Notice = null)
{
    public static ProductAction? Read(string? json) =>
        json is null ? null : JsonSerializer.Deserialize<ProductAction>(json);
}

public sealed record ProductDraft(
    Guid Id,
    string? Name = null,
    string? Url = null,
    string? Store = null,
    decimal? TargetPrice = null,
    string Currency = "SEK",
    decimal? Quantity = 1,
    string Unit = "item")
{
    public decimal? UnitPrice => Quantity > 0 && TargetPrice.HasValue
        ? decimal.Round(TargetPrice.Value / Quantity.Value, 6) : null;
}
