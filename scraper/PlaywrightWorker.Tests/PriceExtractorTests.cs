namespace PriceWatch.PlaywrightWorker.Tests;

public class PriceExtractorTests
{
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
