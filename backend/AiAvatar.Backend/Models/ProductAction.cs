using System.Text.Json;
using AiAvatar.Backend.Services.Products;

namespace AiAvatar.Backend.Models;

// The last assistant message is the authority for a conversation's pending draft.
// Older messages retain their own previews, but can never authorize a write.
public sealed record ProductAction(string Status, ProductDraft? Draft = null, string? Notice = null,
    string Operation = "create", ProductSelection? Selection = null, TrackedProduct? Original = null,
    ProductProposal? Proposal = null, Guid? SelectionId = null)
{
    public static ProductAction? Read(string? json) =>
        json is null ? null : JsonSerializer.Deserialize<ProductAction>(json);
}

public sealed record ProductSelection(string Query, int Page, bool HasNext, TrackedProduct[] Items, bool ArchivedOnly = false);

public sealed record ProductProposal(string Text, ProductIntent Fields, bool ReplaceUrl);

public sealed record TrackedProduct(string Id, string Name, string? Url, string? Store, decimal? TargetPrice,
    string Currency, string? ArchivedAt, long ListingRevision, string Version, decimal? CurrentPrice = null)
{
    public ProductDraft AsDraft(Guid previewId) => new(previewId, Name, Url, Store, TargetPrice, Currency);
}

public sealed record ProductDraft(
    Guid Id,
    string? Name = null,
    string? Url = null,
    string? Store = null,
    decimal? TargetPrice = null,
    string Currency = "SEK");
