using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace PriceWatch.PlaywrightWorker;

internal static partial class PriceExtractor
{
    private static readonly string[] MetaSelectors =
    [
        "meta[itemprop=\"price\"]",
        "meta[property=\"product:price:amount\"]",
        "meta[property=\"og:price:amount\"]",
    ];

    private static readonly string[] IdentifierFields = ["productID", "sku", "mpn"];

    public static async Task<(double? Price, string? Method)> ExtractAsync(
        IPage? page, string name, Uri target, Func<string, Task<string?>>? getMarkdown)
    {
        if (page is not null)
        {
            var scripts = await page.Locator("script[type=\"application/ld+json\"]").AllTextContentsAsync();
            if (ExtractJsonLd(scripts, name, target.OriginalString) is double structured && structured > 0)
                return (structured, "json-ld");
        }

        if (IsApotea(target))
            return await ExtractApoteaFallbackAsync(page, target, getMarkdown);

        if (page is null)
            return (null, null);

        foreach (var selector in MetaSelectors)
        {
            var meta = page.Locator(selector).First;
            try
            {
                if (await meta.CountAsync() > 0 &&
                    ParsePrice(await meta.GetAttributeAsync("content")) is double price)
                    return (price, "meta");
            }
            catch (PlaywrightException)
            {
                // Dynamic pages can replace a meta tag between Count and GetAttribute.
                continue;
            }
        }
        return (null, null);
    }

    private static bool IsApotea(Uri target) => target.IdnHost.TrimEnd('.') is "apotea.se" or "www.apotea.se";

    private static async Task<(double? Price, string? Method)> ExtractApoteaFallbackAsync(
        IPage? page, Uri target, Func<string, Task<string?>>? getMarkdown)
    {
        if (getMarkdown is not null && ApoteaProductUrl(target) is { } productUrl)
        {
            try
            {
                var markdown = await getMarkdown(productUrl + ".md");
                if (markdown is not null && ExtractApoteaMarkdown(markdown, productUrl) is double amount)
                    return (amount, "markdown");
            }
            catch (Exception error) when (error is PlaywrightException or TimeoutException)
            {
                Console.Error.WriteLine($"Apotea Markdown request failed: {error.GetType().Name}.");
            }
        }

        if (page is null)
            return (null, null);

        var prices = await page.Locator("#price-info > span.price:visible").AllInnerTextsAsync();
        return ParsePrice(prices.FirstOrDefault()) is double price ? (price, "html") : (null, null);
    }

    // Apotea publishes the same product price at /{slug}.md (https://www.apotea.se/llms.txt).
    internal static string? ApoteaProductUrl(Uri target)
    {
        var path = target.AbsolutePath.TrimEnd('/');
        if (!IsApotea(target) || path.Length < 2 || path.AsSpan(1).Contains('/'))
            return null;
        return "https://www.apotea.se" + path;
    }

    internal static double? ExtractApoteaMarkdown(string markdown, string productUrl)
    {
        using var reader = new StringReader(markdown);
        if (reader.ReadLine() != "---")
            return null;

        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line == "---")
            {
                if (fields.GetValueOrDefault("type") != "\"product\"" ||
                    fields.GetValueOrDefault("currency") != "\"SEK\"" ||
                    fields.GetValueOrDefault("url") != $"\"{productUrl}\"")
                    return null;

                return double.TryParse(fields.GetValueOrDefault("price"), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var price) && double.IsFinite(price) && price > 0 ? price : null;
            }

            var separator = line.IndexOf(':');
            if (separator > 0 && !fields.TryAdd(line[..separator], line[(separator + 1)..].Trim()))
                return null;
        }
        return null;
    }

    internal static double? ExtractJsonLd(IEnumerable<string> scripts, string name, string url)
    {
        var products = new List<JsonElement>();
        foreach (var script in scripts)
        {
            try
            {
                using var document = JsonDocument.Parse(script);
                products.AddRange(FindProducts(document.RootElement).Select(product => product.Clone()));
            }
            catch (JsonException)
            {
                // Malformed blocks are common on pages with several JSON-LD scripts.
                continue;
            }
        }

        var targetUrl = Normalize(url).TrimEnd('/');
        var targetName = Normalize(name);
        JsonElement selected = default;
        if (targetUrl.Length > 0)
        {
            selected = products.FirstOrDefault(product => ProductUrls(product).Contains(targetUrl));
            if (selected.ValueKind == JsonValueKind.Undefined)
                selected = products.FirstOrDefault(product => IdentifierFields.Any(field =>
                    ContainsNonempty(targetUrl, Normalize(Text(Property(product, field))))));
        }
        if (selected.ValueKind == JsonValueKind.Undefined && targetName.Length > 0)
        {
            selected = products.FirstOrDefault(product =>
            {
                var productName = Normalize(Text(Property(product, "name")));
                return ContainsNonempty(targetName, productName)
                    || (productName.Length > 0 && productName.Contains(targetName, StringComparison.Ordinal));
            });
        }
        if (selected.ValueKind == JsonValueKind.Undefined && products.Count == 1)
            selected = products[0];

        foreach (var offer in Elements(Property(selected, "offers")))
        {
            var price = ParsePrice(Property(offer, "price"))
                ?? ParsePrice(Property(Property(offer, "priceSpecification"), "price"));
            if (price is not null)
                return price;
        }
        return null;
    }

    private static IEnumerable<JsonElement> FindProducts(JsonElement value)
    {
        foreach (var entry in Elements(value))
        {
            if (entry.ValueKind == JsonValueKind.Array)
            {
                foreach (var product in FindProducts(entry))
                    yield return product;
                continue;
            }

            if (Elements(Property(entry, "@type")).Any(type => type.ValueKind == JsonValueKind.String
                    && type.GetString() == "Product"))
                yield return entry;
            foreach (var product in FindProducts(Property(entry, "@graph")))
                yield return product;
        }
    }

    private static IEnumerable<string> ProductUrls(JsonElement product)
    {
        yield return Normalize(Text(Property(product, "url"))).TrimEnd('/');
        foreach (var offer in Elements(Property(product, "offers")))
            yield return Normalize(Text(Property(offer, "url"))).TrimEnd('/');
    }

    private static IEnumerable<JsonElement> Elements(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Array)
            return value.EnumerateArray();
        return value.ValueKind == JsonValueKind.Undefined ? [] : [value];
    }

    private static JsonElement Property(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var property)
            ? property
            : default;

    private static string? Text(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.GetRawText(),
        _ => null,
    };

    private static string Normalize(string? value) => value?.Trim().ToLowerInvariant() ?? "";

    private static bool ContainsNonempty(string value, string term) =>
        term.Length > 0 && value.Contains(term, StringComparison.Ordinal);

    private static double? ParsePrice(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)
            ? double.IsFinite(number) ? number : null
            : ParsePrice(Text(value));

    internal static double? ParsePrice(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var text = NonPriceCharacters().Replace(value.Trim(), "").Replace(" ", "");
        var comma = text.LastIndexOf(',');
        var dot = text.LastIndexOf('.');
        if (comma >= 0 && dot >= 0)
            text = comma > dot ? text.Replace(".", "").Replace(',', '.') : text.Replace(",", "");
        else if (comma >= 0)
            text = text.Length - comma == 3 ? text.Replace(',', '.') : text.Replace(",", "");
        else if (dot >= 0 && text.Length - dot == 4)
            text = text.Replace(".", "");

        return double.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var price)
            && double.IsFinite(price) ? price : null;
    }

    [GeneratedRegex(@"[^\d.,\s]")]
    private static partial Regex NonPriceCharacters();
}
