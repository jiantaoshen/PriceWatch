using AiAvatar.Backend.Models;
using AiAvatar.Backend.Services.Products;

namespace AiAvatar.Backend.Tests;

public sealed class ProductIntentTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly ProductDraft Notebook = new(
        Guid.NewGuid(), "Notebook", "https://www.webhallen.se/product/123", "webhallen", 20);
    private const string Apotea = "https://www.apotea.se/drop-it-endospipetter-20-x-5-ml";
    private const string MixedEdit = "把网页换成" + Apotea + "，同时target price换成40kr";

    [Fact]
    public async Task StructuredCommandsUseOnlyTheFastPath()
    {
        var model = new Extractor(null);
        var draft = await ProductParser.ParseAsync("https://www.webhallen.se/product/123 Notebook target price is 20", null, model, Token);
        Assert.Equal("Notebook", draft?.Name);
        var changed = await ProductParser.ParseAsync("target price换成40kr", draft, model, Token);
        Assert.Equal(40m, changed?.TargetPrice);
        Assert.Empty(model.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MixedEditAppliesBothFieldsEvenWhenTheModelIsUnavailable(bool available)
    {
        var model = new Extractor(available ? new(TargetPrice: new("set", "40"), Currency: "kr") : null);
        var result = await ProductParser.ParseAsync(MixedEdit, Notebook, model, Token);
        var call = Assert.Single(model.Calls);
        Assert.Equal("把网页换成[URL]，同时target price换成40kr", call);
        Assert.Equal(Notebook with { Url = Apotea, Store = "apotea", TargetPrice = 40 }, result);
    }

    [Fact]
    public async Task NaturalEditsApplyOnlyRequestedValues()
    {
        var model = new Extractor(new(Name: "Drop It", TargetPrice: new("set", "25")));
        var result = await ProductParser.ParseAsync("这个太贵了，改成25吧，名字也顺便换成 Drop It", Notebook, model, Token);
        Assert.Single(model.Calls);
        Assert.Equal(Notebook with { Name = "Drop It", TargetPrice = 25 }, result);
    }

    [Fact]
    public async Task NaturalCreationGetsTheLiteralLinkFromTheUser()
    {
        var model = new Extractor(new(Name: "ThinkPad X1", TargetPrice: new("set", "9000"), Currency: "SEK"));
        var result = await ProductParser.ParseAsync(
            "帮我盯一下 https://shop.example.se/p/32 这款 ThinkPad X1，降到 9000 kr 提醒我", null, model, Token);
        Assert.Equal("ThinkPad X1", result?.Name);
        Assert.Equal("example", result?.Store);
        Assert.Equal(9000m, result?.TargetPrice);
        Assert.Equal("SEK", result?.Currency);
    }

    [Fact]
    public async Task RelativeChangesAreComputedByTheServer()
    {
        var model = new Extractor(new(TargetPrice: new("double")));
        var result = await ProductParser.ParseAsync("价格翻倍", Notebook, model, Token);
        Assert.Equal(Notebook with { TargetPrice = 40 }, result);
        Assert.Null(ProductIntentValidation.Apply(new(TargetPrice: new("double")), "别动", Notebook));
        Assert.Null(ProductIntentValidation.Apply(new(TargetPrice: new("double")), "翻倍", Notebook with { TargetPrice = 9_000_000_000m }));
    }

    [Fact]
    public async Task InvalidOrInventedValuesCannotEnterThePreview()
    {
        Assert.Null(ProductIntentValidation.Apply(new(Name: "Other"), "买两个", Notebook));
        Assert.Null(ProductIntentValidation.Apply(new(TargetPrice: new("set", "25")), "改成125吧", Notebook));
        Assert.Null(ProductIntentValidation.Apply(new(TargetPrice: new("set", "-1")), "改成-1", Notebook));
        Assert.Null(ProductIntentValidation.Apply(new(Currency: "USD"), "改成25吧", Notebook));
        var model = new Extractor(new(TargetPrice: new("set", "5"), Name: "invented"));
        var draft = await ProductParser.ParseAsync(MixedEdit, Notebook, model, Token);
        Assert.Equal(Notebook with { Url = Apotea, Store = "apotea", TargetPrice = 40 }, draft);
    }

    [Fact]
    public async Task EnglishConjunctionIsNotACurrency()
    {
        var draft = await ProductParser.ParseAsync("Change the target price to 50 and show it.", Notebook, null, Token);
        Assert.Equal(Notebook with { TargetPrice = 50 }, draft);
    }

    [Theory]
    [InlineData("price -20%", 80)]
    [InlineData("target price +12,5%", 112.5)]
    [InlineData("价格-10％", 90)]
    public async Task UnambiguousEditsSkipTheModel(string input, double price)
    {
        var model = new Extractor(null);
        var draft = Notebook with { TargetPrice = 100 };
        var updated = await ProductParser.ParseAsync(input, draft, model, Token);
        Assert.Empty(model.Calls);
        Assert.Equal(draft with { TargetPrice = (decimal)price }, updated);
    }

    [Fact]
    public async Task ConversationalEditsApplyToTheLatestDraft()
    {
        var draft = Notebook with { TargetPrice = 100 };
        var lower = new Extractor(new(TargetPrice: new("decrease_percentage", "20")));
        var updated = await ProductParser.ParseAsync("这个价格有点贵，降低20%，其他不变。", draft, lower, Token);
        Assert.Single(lower.Calls);
        Assert.Equal(draft with { TargetPrice = 80 }, updated);

        var raise = new Extractor(new(TargetPrice: new("increase_percentage", "12.5")));
        var next = await ProductParser.ParseAsync("Raise the price by 12.5 percent", updated, raise, Token);
        Assert.Single(raise.Calls);
        Assert.Equal(draft with { TargetPrice = 90 }, next);
    }

    [Fact]
    public async Task ARelativeEditCannotPartiallyApplyOrFallBackToAnAbsoluteValue()
    {
        var invalid = new Extractor(new(Name: "Other", TargetPrice: new("decrease_percentage", "20")));
        var text = "把价格降低20%";
        Assert.Equal(Notebook, await ProductParser.ParseAsync(text, Notebook, invalid, Token));
        Assert.Equal(Notebook, await ProductParser.ParseAsync(text, Notebook, null, Token));
        Assert.Equal(Notebook, await ProductParser.ParseAsync("price -100%", Notebook, null, Token));
        Assert.Equal(Notebook, await ProductParser.ParseAsync("qty -2", Notebook, null, Token));
        var missing = Notebook with { TargetPrice = null };
        Assert.Equal(missing, await ProductParser.ParseAsync("price +10%", missing, null, Token));
        Assert.Null(ProductIntentValidation.Apply(new(TargetPrice: new("set", "20")), "降低20%", Notebook));
        Assert.Null(ProductIntentValidation.Apply(new(TargetPrice: new("increase_percentage", "10")), "price -10%", Notebook));
        Assert.Null(ProductIntentValidation.Apply(new(TargetPrice: new("increase_percentage", "12")), "上涨10%", Notebook));
    }

    [Fact]
    public async Task NaturalLanguageCannotBePartiallyConsumedByASimpleRule()
    {
        var model = new Extractor(new ProductIntent());
        Assert.Equal(Notebook, await ProductParser.ParseAsync("Please don't change the price to 35", Notebook, model, Token));
        Assert.Single(model.Calls);
        var rounded = await ProductParser.ParseAsync("price +5%", Notebook with { TargetPrice = 1.001m }, null, Token);
        Assert.Equal(1.0511m, rounded?.TargetPrice);
    }

    private sealed class Extractor(ProductIntent? intent) : IProductIntentExtractor
    {
        public List<string> Calls { get; } = [];

        public Task<ProductIntent?> ExtractAsync(string text, ProductDraft? previous, CancellationToken token)
        {
            Calls.Add(text);
            return Task.FromResult(intent);
        }
    }
}
