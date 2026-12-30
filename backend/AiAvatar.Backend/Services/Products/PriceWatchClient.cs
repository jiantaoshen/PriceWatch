using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using AiAvatar.Backend.Models;

namespace AiAvatar.Backend.Services.Products;

internal union ProductWriteResult(ProductSaved, ProductRejected, ProductUnavailable, ProductOutcomeUnknown);
internal sealed record ProductSaved;
internal sealed record ProductRejected;
internal sealed record ProductUnavailable;
internal sealed record ProductOutcomeUnknown;

public sealed class PriceWatchClient(HttpClient http, IConfiguration configuration, ILogger<PriceWatchClient> logger)
{
    private const string SavePath = "api/mutations/save-item";
    private const string DeletePath = "api/mutations/delete-item";
    private sealed record Saved(string Redirect);
    private sealed record Page(bool HasNext, TrackedProduct[] Items);

    internal async Task<ProductSelection?> SearchAsync(string intent, string query, int page, CancellationToken token,
        bool archivedOnly = false)
    {
        var fields = new Dictionary<string, string>
        {
            ["intent"] = intent, ["q"] = query,
            ["page"] = page.ToString(CultureInfo.InvariantCulture),
        };
        if (archivedOnly) fields["archived_only"] = "1";
        var (_, result) = await PostAsync<Page>("internal/chat/products", fields, token);
        return result is { Items: not null } ? new(query, page, result.HasNext, result.Items, archivedOnly) : null;
    }

    internal Task<ProductWriteResult> CreateAsync(ProductDraft draft, CancellationToken token) =>
        WriteAsync(SavePath, new() { ["draft_id"] = draft.Id.ToString() }, ItemPath(draft.Id.ToString()), draft, token);

    internal Task<ProductWriteResult> ChangeAsync(TrackedProduct original, ProductDraft draft, CancellationToken token) =>
        WriteAsync(SavePath, new()
        {
            ["id"] = original.Id, ["version"] = original.Version,
            ["listing_revision"] = original.ListingRevision.ToString(CultureInfo.InvariantCulture),
        }, ItemPath(original.Id), draft, token);

    internal Task<ProductWriteResult> DeleteAsync(TrackedProduct original, CancellationToken token) =>
        WriteAsync(DeletePath, new() { ["id"] = original.Id, ["version"] = original.Version }, "/product", null, token);

    private static string ItemPath(string id) => $"/items/{Uri.EscapeDataString(id)}";

    private async Task<ProductWriteResult> WriteAsync(string path, Dictionary<string, string> fields,
        string expectedRedirect, ProductDraft? draft, CancellationToken token)
    {
        if (draft is not null)
        {
            fields["name"] = draft.Name!;
            fields["currency"] = draft.Currency;
            fields["target_price"] = draft.TargetPrice?.ToString(CultureInfo.InvariantCulture) ?? "";
            fields["url"] = draft.Url ?? "";
            fields["store"] = draft.Store ?? "";
        }
        var (status, saved) = await PostAsync<Saved>(path, fields, token);
        if (saved?.Redirect == expectedRedirect) return new ProductSaved();
        return status switch
        {
            HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.RequestEntityTooLarge
                or HttpStatusCode.UnprocessableEntity => new ProductRejected(),
            HttpStatusCode.NotFound when fields.ContainsKey("id") => new ProductRejected(),
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound
                or HttpStatusCode.MethodNotAllowed or HttpStatusCode.UnsupportedMediaType
                or HttpStatusCode.ServiceUnavailable => new ProductUnavailable(),
            _ => new ProductOutcomeUnknown(),
        };
    }

    private async Task<(HttpStatusCode? Status, T? Result)> PostAsync<T>(
        string path, Dictionary<string, string> fields, CancellationToken token) where T : class
    {
        token.ThrowIfCancellationRequested();
        var key = configuration["PRICEWATCH_CHAT_KEY"];
        if (string.IsNullOrWhiteSpace(key))
        {
            logger.LogWarning("PriceWatch chat access is not configured");
            return (HttpStatusCode.ServiceUnavailable, null);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-PriceWatch-Chat", key);
        request.Content = new FormUrlEncodedContent(fields);
        try
        {
            using var response = await http.SendAsync(request, token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("PriceWatch returned HTTP {StatusCode} for {Path}", (int)response.StatusCode, path);
                return (response.StatusCode, null);
            }
            return (response.StatusCode, await response.Content.ReadFromJsonAsync<T>(token));
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            logger.LogWarning("PriceWatch timed out during {Path}", path);
            return (null, null);
        }
        catch (HttpRequestException error) when (error.HttpRequestError == HttpRequestError.NameResolutionError ||
            error.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionRefused })
        {
            logger.LogWarning(error, "Could not connect to PriceWatch for {Path}", path);
            return (HttpStatusCode.ServiceUnavailable, null);
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or IOException)
        {
            logger.LogWarning(error, "Could not verify the PriceWatch response for {Path}", path);
            return (null, null);
        }
    }
}
