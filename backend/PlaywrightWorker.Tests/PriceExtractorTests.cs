using Microsoft.Playwright;

namespace PriceWatch.PlaywrightWorker.Tests;

public class PriceExtractorTests
{
    private const string ProductUrl = "https://www.apotea.se/drops";

    [Theory]
    [InlineData(ProductUrl, ProductUrl)]
    [InlineData("https://apotea.se/drops/?utm_source=test#details", ProductUrl)]
    [InlineData("https://notapotea.se/drops", null)]
    [InlineData("https://www.apotea.se.example/drops", null)]
    [InlineData("https://www.apotea.se/", null)]
    [InlineData("https://www.apotea.se/account/orders", null)]
    public void OnlyApoteaProductPathsUseMarkdown(string url, string? expected) =>
        Assert.Equal(expected, PriceExtractor.ApoteaProductUrl(new Uri(url)));

    [Theory]
    [InlineData("product", "drops", "SEK", "price: 45.00", 45d)]
    [InlineData("product", "drops", "SEK", "price: 42.50", 42.5)]
    [InlineData("category", "drops", "SEK", "price: 45", null)]
    [InlineData("product", "other", "SEK", "price: 45", null)]
    [InlineData("product", "drops", "EUR", "price: 45", null)]
    [InlineData("product", "drops", "SEK", "", null)]
    [InlineData("product", "drops", "SEK", "price: 0", null)]
    [InlineData("product", "drops", "SEK", "price: 45 kr 450 kr/l", null)]
    [InlineData("product", "drops", "SEK", "price: 45\nprice: 59", null)]
    public void ReadsOnlyMatchingApoteaProductMetadata(string type, string slug, string currency,
        string priceField, double? expected)
    {
        var markdown = $"""
            ---
            url: "https://www.apotea.se/{slug}"
            type: "{type}"
            {priceField}
            currency: "{currency}"
            shipping_price: 29.00
            ---
            price: 99
            """;

        Assert.Equal(expected, PriceExtractor.ExtractApoteaMarkdown(markdown, ProductUrl));
    }

    [Fact]
    public async Task UsesJsonLdBeforeStoreFallbacks()
    {
        using var playwright = await Playwright.CreateAsync();
        Assert.SkipUnless(File.Exists(playwright.Firefox.ExecutablePath), "Requires Playwright Firefox.");
        await using var browser = await playwright.Firefox.LaunchAsync();
        var page = await browser.NewPageAsync();
        await page.SetContentAsync("""
            <script type="application/ld+json">
              {"@type":"Product","offers":{"price":99}}
            </script>
            <meta itemprop="price" content="89">
            <div id="stock-price-box">
              <div id="price-info">
                <span class="price" hidden>59 kr</span>
                <span class="price">45 kr</span>
                <div class="unit-price">0,45 kr/ml</div>
              </div>
            </div>
            <div id="recommendations-container"><span class="price">25 kr</span></div>
            """);

        var target = new Uri(ProductUrl);
        var structured = await PriceExtractor.ExtractAsync(page, "Drops", target, UnexpectedRequest);
        Assert.Equal(99d, structured.Price);
        Assert.Equal("json-ld", structured.Method);

        await page.Locator("script").EvaluateAsync("element => element.remove()");
        var markdown = await PriceExtractor.ExtractAsync(page, "Drops", target, GetMarkdownAsync);
        Assert.Equal(42.5d, markdown.Price);
        Assert.Equal("markdown", markdown.Method);

        var html = await PriceExtractor.ExtractAsync(page, "Drops", target, _ => Task.FromResult<string?>(null));
        Assert.Equal(45d, html.Price);
        Assert.Equal("html", html.Method);

        var other = await PriceExtractor.ExtractAsync(page, "Drops", new Uri("https://notapotea.se/drops"), UnexpectedRequest);
        Assert.Equal(89d, other.Price);
        Assert.Equal("meta", other.Method);

        await page.Locator("#price-info span:not([hidden])").EvaluateAsync("element => element.remove()");
        var missing = await PriceExtractor.ExtractAsync(page, "Drops", target, null);
        Assert.Null(missing.Price);
        Assert.Null(missing.Method);

        static Task<string?> UnexpectedRequest(string url) => throw new InvalidOperationException(url);
    }

    [Fact]
    public async Task ApoteaCanUseMarkdownWithoutAnAccessibleProductPage()
    {
        var result = await PriceExtractor.ExtractAsync(null, "Drops", new Uri(ProductUrl), GetMarkdownAsync);
        Assert.Equal(42.5d, result.Price);
        Assert.Equal("markdown", result.Method);
    }

    private static Task<string?> GetMarkdownAsync(string url)
    {
        Assert.Equal(ProductUrl + ".md", url);
        return Task.FromResult<string?>($"""
            ---
            url: "{ProductUrl}"
            type: "product"
            price: 42.50
            currency: "SEK"
            ---
            """);
    }

    [Theory]
    [InlineData("1 299,00 kr", 1299)]
    [InlineData("1.299 kr", 1299)]
    [InlineData("1,299.95", 1299.95)]
    [InlineData("1.299,95", 1299.95)]
    [InlineData("1299.95", 1299.95)]
    public void ReadsLocalizedPrices(string value, double expected) =>
        Assert.Equal(expected, PriceExtractor.ParsePrice(value));

    [Theory]
    [InlineData(null)]
    [InlineData("Kontakta oss")]
    [InlineData("1,2.3.4")]
    public void UnparseablePriceIsAbsent(string? value) =>
        Assert.Null(PriceExtractor.ParsePrice(value));

    [Theory]
    [InlineData("Första", "https://shop.example/second/", 1299.95)]
    [InlineData("Andra", "https://shop.example/foo-AB123", 10d)]
    [InlineData("Butikens Första", "https://shop.example/other", 10d)]
    [InlineData("Tredje", "https://shop.example/other", null)]
    public void MatchesUrlThenIdentifierThenName(string name, string url, double? expected)
    {
        string[] scripts = ["broken JSON", """
            {"@graph": [
              {"@type": "Product", "name": "Första", "sku": "AB123", "offers": {"price": 10}},
              {"@type": ["Thing", "Product"], "name": "Andra", "offers": [
                {"url": "https://shop.example/second"},
                {"priceSpecification": {"price": "1 299,95 kr"}},
                {"price": 99}
              ]}
            ]}
            """];

        Assert.Equal(expected, PriceExtractor.ExtractJsonLd(scripts, name, url));
    }

    [Fact]
    public void UsesTheOnlyProductWhenIdentifiersDoNotMatch()
    {
        string[] scripts = ["""
            [{"@type": "Product", "offers": {"price": 325}}]
            """];
        Assert.Equal(325d, PriceExtractor.ExtractJsonLd(scripts, "Other", "https://shop.example"));
    }
}
