using System.Globalization;
using System.Net.Http.Json;
using AiAvatar.Backend.Models;

namespace AiAvatar.Backend.Services.Products;

public sealed class PriceWatchClient(HttpClient http, IConfiguration configuration)
{
    private sealed record Created(Guid Id);

    internal async Task<bool> CreateAsync(ProductDraft draft, CancellationToken token)
    {
        var key = configuration["PRICEWATCH_CHAT_KEY"];
        if (string.IsNullOrEmpty(key)) return false;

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
            return response.IsSuccessStatusCode
                && (await response.Content.ReadFromJsonAsync<Created>(token))?.Id == draft.Id;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return false; }
        catch (HttpRequestException) { return false; }
        catch (System.Text.Json.JsonException) { return false; }
    }
}
