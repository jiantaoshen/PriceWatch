namespace AiAvatar.Backend.Services.Products;

internal interface IProductRequestExtractor
{
    Task<ProductRequestIntent?> ExtractRequestAsync(string text, CancellationToken token);
}

internal sealed record ProductRequestIntent(string Operation, string? Query = null, string? Name = null,
    ProductChange? TargetPrice = null, string? Currency = null, bool ReplaceUrl = false, bool ArchivedOnly = false);
