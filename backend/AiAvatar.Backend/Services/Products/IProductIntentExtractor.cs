using AiAvatar.Backend.Models;

namespace AiAvatar.Backend.Services.Products;

public interface IProductIntentExtractor
{
    Task<ProductIntent?> ExtractAsync(string text, ProductDraft? previous, CancellationToken token);
}

// Only suggestions. Links, identity, persistence and confirmation remain server-owned.
public sealed record ProductIntent(
    string? Name = null, ProductChange? TargetPrice = null, string? Currency = null);

public sealed record ProductChange(string Operation, string? Value = null);
