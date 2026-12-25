using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using AiAvatar.Backend.Models;

namespace AiAvatar.Backend.Services.Products;

internal union ProductCreationResult(ProductCreated, ProductRejected, ProductUnavailable, ProductOutcomeUnknown);
internal sealed record ProductCreated;
internal sealed record ProductRejected;
internal sealed record ProductUnavailable;
internal sealed record ProductOutcomeUnknown;

public sealed class PriceWatchClient(HttpClient http, IConfiguration configuration, ILogger<PriceWatchClient> logger)
{
    private sealed record Created(Guid Id);

    internal async Task<ProductCreationResult> CreateAsync(ProductDraft draft, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var key = configuration["PRICEWATCH_CHAT_KEY"];
        if (string.IsNullOrWhiteSpace(key))
        {
            logger.LogWarning("PriceWatch chat access is not configured");
            return new ProductUnavailable();
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "internal/chat/products");
        request.Headers.Add("X-PriceWatch-Chat", key);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["draft_id"] = draft.Id.ToString(),
            ["name"] = draft.Name!,
            ["url"] = draft.Url!,
            ["store"] = draft.Store!,
            ["currency"] = draft.Currency,
            ["unit"] = draft.Unit,
            ["comparison_quantity"] = draft.Quantity!.Value.ToString(CultureInfo.InvariantCulture),
            ["target_price"] = draft.TargetPrice!.Value.ToString(CultureInfo.InvariantCulture),
            ["tracking_enabled"] = "on",
        });
        try
        {
            using var response = await http.SendAsync(request, token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("PriceWatch returned HTTP {StatusCode} for draft {DraftId}", (int)response.StatusCode, draft.Id);
                return response.StatusCode switch
                {
                    HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.RequestEntityTooLarge
                        or HttpStatusCode.UnprocessableEntity => new ProductRejected(),
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound
                        or HttpStatusCode.MethodNotAllowed or HttpStatusCode.UnsupportedMediaType
                        or HttpStatusCode.ServiceUnavailable => new ProductUnavailable(),
                    _ => new ProductOutcomeUnknown(),
                };
            }

            var created = await response.Content.ReadFromJsonAsync<Created>(token);
            if (created?.Id == draft.Id) return new ProductCreated();
            logger.LogWarning("PriceWatch did not confirm the requested draft {DraftId}", draft.Id);
            return new ProductOutcomeUnknown();
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            logger.LogWarning("PriceWatch timed out while saving draft {DraftId}", draft.Id);
            return new ProductOutcomeUnknown();
        }
        catch (HttpRequestException error) when (error.HttpRequestError == HttpRequestError.NameResolutionError ||
            error.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionRefused })
        {
            logger.LogWarning(error, "Could not connect to PriceWatch for draft {DraftId}", draft.Id);
            return new ProductUnavailable();
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or IOException)
        {
            logger.LogWarning(error, "Could not verify the PriceWatch response for draft {DraftId}", draft.Id);
            return new ProductOutcomeUnknown();
        }
    }
}
