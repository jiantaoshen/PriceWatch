using System.Net;
using System.Net.Http.Json;
using AiAvatar.Backend.Models;
using AiAvatar.Backend.Services;
using AiAvatar.Backend.Services.Concurrency;
using AiAvatar.Backend.Services.Persistence;
using AiAvatar.Backend.Services.Products;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace AiAvatar.Backend.Tests;

public sealed class ProductCreationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("https://www.webhallen.se/p?id=12&x=3\u00a0Notebook target price is 20", "webhallen", "Notebook", "SEK", "20")]
    [InlineData("https://shop.example.co.uk Book 20,50 kr", "example", "Book", "SEK", "20.50")]
    [InlineData("https://shop.test.com Tablet target price: 30.5 USD", "test", "Tablet", "USD", "30.5")]
    [InlineData("http://example.se RTX 5070 Ti target: 599 EUR", "example", "RTX 5070 Ti", "EUR", "599")]
    [InlineData("https://example.se Please track my Lenovo ThinkPad X1 target price 150 USD", "example", "Lenovo ThinkPad X1", "USD", "150")]
    [InlineData("https://example.se Coffee 500g target price 12.50 EUR", "example", "Coffee 500g", "EUR", "12.50")]
    [InlineData("https://example.se Paper notebook 20", "example", "Paper notebook", "SEK", "20")]
    public async Task ParsesStructuredInputWithoutModel(string text, string store, string name,
        string currency, string price)
    {
        var draft = await ProductParser.ParseAsync(text, null, null, Token);
        Assert.NotNull(draft);
        Assert.Equal(name, draft.Name);
        Assert.Equal(store, draft.Store);
        Assert.Equal(currency, draft.Currency);
        Assert.Equal(price, draft.TargetPrice?.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("http://127.0.0.1")]
    [InlineData("http://localhost")]
    [InlineData("https://user:pass@example.se")]
    [InlineData("http://example.se:8080/a")]
    public async Task RejectsUnsafeLinks(string url)
    {
        var draft = await ProductParser.ParseAsync($"{url} Notebook price 20", null, null, Token);
        Assert.Null(draft?.Url);
    }

    [Fact]
    public async Task UnrelatedMessagesAndEmptyCommandsCannotWrite()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        var handler = new ProductHandler();
        using var http = Client(handler);
        var products = Service(fixture, http);
        foreach (var message in new[] { "ok", "what is newitem:?", "https://example.se notebook 20" })
            Assert.Null(await products.TryHandleAsync(new(null, Guid.NewGuid(), message), Token));
        foreach (var message in new[] { "newitem:", "NewItem: ajksdhka", "newitem:???!" })
            Assert.Equal("invalid", (await products.TryHandleAsync(new(null, Guid.NewGuid(), message), Token))?.ProductAction?.Status);
        Assert.Empty(handler.Ids);
    }

    [Fact]
    public async Task ReplacementPromptsForTheNewProductName()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        using var http = Client(new ProductHandler());
        var turns = new ChatTurnService(null!, new ChatTurnRepository(fixture.Db), null!,
            new ConversationTurnGate(), Service(fixture, http));
        var start = await ExecuteOkAsync(turns, new(null, Guid.NewGuid(),
            "newitem: https://www.amazon.se/dp/B0F2G4131M?psc=1 target price 500kr"));
        Task<ChatResponse> Send(string message) => ExecuteOkAsync(turns, new(start.ConversationId, Guid.NewGuid(), message));

        Assert.Equal("What is the product name?", start.Content);
        const string productName = "adidas Men's Terrex Eastrail 3 Climaproof Hiking Shoes";
        var preview = await Send(productName);
        Assert.Contains("Target price: 500 kr", preview.Content);
        Assert.Contains($"Name: {productName}", preview.Content);

        var replacement = await Send("newitem: https://example.se target price 30");
        Assert.Contains("The new draft replaces the previous one.", replacement.Content);
        Assert.Contains("What is the product name?", replacement.Content);
        var named = await Send("Notebook");
        Assert.Contains("Name: Notebook", named.Content);
        Assert.Contains("Target price: 30 kr", named.Content);
        var cancelled = await Send("cancel");
        Assert.Equal("Cancelled. No product was created.", cancelled.Content);
    }

    [Fact]
    public async Task DraftSurvivesReloadAndNeedsExplicitConfirmationAfterEdits()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        var handler = new ProductHandler();
        using var http = Client(handler);
        var products = Service(fixture, http);
        var turns = new ChatTurnService(null!, new ChatTurnRepository(fixture.Db), null!, new ConversationTurnGate(), products);
        var start = await ExecuteOkAsync(turns, new(null, Guid.NewGuid(),
            "  NEWITEM: https://example.se/a target price is 20"));
        var id = start.ConversationId;
        Task<ChatResponse> Send(string message) => ExecuteOkAsync(turns, new(id, Guid.NewGuid(), message));

        Assert.Equal("What is the product name?", start.Content);
        Assert.Equal("incomplete", (await Send("yes")).ProductAction?.Status);
        var preview = await Send("Notebook");
        Assert.Null(preview.Telemetry);
        Assert.Contains("Target price: 20 kr", preview.Content);
        Assert.Null(await products.TryHandleAsync(new(Guid.NewGuid(), Guid.NewGuid(), "ok"), Token));
        fixture.Db.ChangeTracker.Clear();
        var archive = await new ConversationArchiveReader(fixture.Db).GetAsync(id, Token);
        Assert.NotNull(archive);
        Assert.Equal(preview.ProductAction, archive.Messages.Last().ProductAction);
        Assert.Equal(25m, (await Send("yes, but change price to 25")).ProductAction?.Draft?.TargetPrice);
        var edited = await Send("Can you change the price to 30?");
        Assert.Equal(30m, edited.ProductAction?.Draft?.TargetPrice);
        Assert.Contains("Reply yes or ok to create this product.", edited.Content);
        var updated = (await Send("ok?")).ProductAction;
        Assert.Equal("preview", updated?.Status);
        var stale = await ExecuteOkAsync(turns, new(id, Guid.NewGuid(), "ok", preview.ProductAction!.Draft!.Id.ToString()));
        Assert.Equal("preview", stale.ProductAction?.Status);
        Assert.NotNull(stale.ProductAction?.Notice);
        Assert.Empty(handler.Ids);

        handler.Fail = true;
        var retry = await Send("yes");
        Assert.Equal("retry", retry.ProductAction?.Status);
        Assert.Contains("I couldn't confirm whether PriceWatch saved the product.", retry.Content);
        handler.Fail = false;
        var confirmation = new ChatRequest(id, Guid.NewGuid(), " OK! ", updated!.Draft!.Id.ToString());
        var result = await ExecuteOkAsync(turns, confirmation);
        Assert.Equal("created", result.ProductAction?.Status);
        Assert.Equal("Created Notebook.", result.Content);
        Assert.Equal(result, await ExecuteOkAsync(turns, confirmation));
        Assert.Equal(2, handler.Ids.Count);
        Assert.Equal(30m, handler.Price);
        Assert.All(handler.Ids, guid => Assert.Equal(updated!.Draft!.Id, guid));
        Assert.Null(await products.TryHandleAsync(new(id, Guid.NewGuid(), "ok"), Token));
    }

    [Fact]
    public async Task ReplacementAndCancellationDiscardThePreviousDraft()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        var handler = new ProductHandler();
        using var http = Client(handler);
        var products = Service(fixture, http);
        var turns = new ChatTurnService(null!, new ChatTurnRepository(fixture.Db), null!, new ConversationTurnGate(), products);
        var start = await ExecuteOkAsync(turns, new(null, Guid.NewGuid(), "newitem: Notebook price 20"));
        var id = start.ConversationId;
        Task<ChatResponse> Send(string message) => ExecuteOkAsync(turns, new(id, Guid.NewGuid(), message));
        Assert.Equal("preview", (await Send("https://example.se")).ProductAction?.Status);
        var replacement = await Send("newitem: https://example.se/item RTX 5070");
        Assert.NotEqual(start.ProductAction?.Draft?.Id, replacement.ProductAction?.Draft?.Id);
        Assert.Null(replacement.ProductAction?.Draft?.TargetPrice);
        Assert.Equal("preview", (await Send("599")).ProductAction?.Status);
        Assert.Equal("cancelled", (await Send("no")).ProductAction?.Status);
        Assert.Null(await products.TryHandleAsync(new(id, Guid.NewGuid(), "yes"), Token));
        Assert.Empty(handler.Ids);
    }

    [Fact]
    public async Task ReplayingAnAdjustmentDoesNotApplyItTwiceAndConfirmationSavesTheFinalValues()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        var handler = new ProductHandler();
        using var http = Client(handler);
        var turns = new ChatTurnService(null!, new ChatTurnRepository(fixture.Db), null!,
            new ConversationTurnGate(), Service(fixture, http));
        var start = await ExecuteOkAsync(turns, new(null, Guid.NewGuid(), "newitem: https://example.se Notebook price 100"));
        var id = start.ConversationId;
        var discount = new ChatRequest(id, Guid.NewGuid(), "price -20%");
        var discounted = await ExecuteOkAsync(turns, discount);
        Assert.Equal(discounted, await ExecuteOkAsync(turns, discount));
        var increment = new ChatRequest(id, Guid.NewGuid(), "price +12.5%");
        var updated = await ExecuteOkAsync(turns, increment);
        Assert.Equal(updated, await ExecuteOkAsync(turns, increment));
        Assert.Equal(90m, updated.ProductAction?.Draft?.TargetPrice);
        Assert.NotEqual(discounted.ProductAction?.Draft?.Id, updated.ProductAction?.Draft?.Id);
        Assert.Empty(handler.Ids);

        var confirmation = new ChatRequest(id, Guid.NewGuid(), "ok", updated.ProductAction!.Draft!.Id.ToString());
        var saved = await ExecuteOkAsync(turns, confirmation);
        Assert.Equal("created", saved.ProductAction?.Status);
        Assert.Equal(saved, await ExecuteOkAsync(turns, confirmation));
        Assert.Single(handler.Ids);
        Assert.Equal(90m, handler.Price);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Conflict)]
    public async Task RejectedDraftMustChangeBeforeAnotherSubmission(HttpStatusCode status)
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        var handler = new ProductHandler { Respond = () => new(status) { Content = new StringContent("internal detail") } };
        using var http = Client(handler);
        var turns = new ChatTurnService(null!, new ChatTurnRepository(fixture.Db), null!,
            new ConversationTurnGate(), Service(fixture, http));
        var start = await ExecuteOkAsync(turns, new(null, Guid.NewGuid(), "newitem: https://example.se Notebook price 20"));
        Task<ChatResponse> Send(string message) => ExecuteOkAsync(turns, new(start.ConversationId, Guid.NewGuid(), message));
        var rejected = await Send("ok");
        Assert.Equal("invalid", rejected.ProductAction?.Status);
        Assert.DoesNotContain("internal detail", rejected.Content);
        Assert.Equal("invalid", (await Send("ok")).ProductAction?.Status);
        Assert.Single(handler.Ids);

        var edited = await Send("price 30");
        Assert.Equal("preview", edited.ProductAction?.Status);
        Assert.NotEqual(handler.Ids[0], edited.ProductAction!.Draft!.Id);
        handler.Respond = null;
        Assert.Equal("created", (await Send("ok")).ProductAction?.Status);
        Assert.Equal(30m, handler.Price);
        Assert.Equal(edited.ProductAction.Draft.Id, handler.Ids[1]);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task UnavailableServiceKeepsPreviewAndCannotEraseAnEarlierUnknownOutcome(HttpStatusCode status)
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        var handler = new ProductHandler { Respond = () => new(status) };
        using var http = Client(handler);
        var turns = new ChatTurnService(null!, new ChatTurnRepository(fixture.Db), null!,
            new ConversationTurnGate(), Service(fixture, http));
        var start = await ExecuteOkAsync(turns, new(null, Guid.NewGuid(), "newitem: https://example.se Notebook price 20"));
        Task<ChatResponse> Send(string message) => ExecuteOkAsync(turns, new(start.ConversationId, Guid.NewGuid(), message));
        var unavailable = await Send("ok");
        Assert.Equal("preview", unavailable.ProductAction?.Status);
        Assert.Contains("npm run dev", unavailable.ProductAction?.Notice);
        handler.Respond = () => new(HttpStatusCode.InternalServerError);
        Assert.Equal("retry", (await Send("ok")).ProductAction?.Status);
        handler.Respond = () => new(status);
        Assert.Equal("retry", (await Send("ok")).ProductAction?.Status);
        Assert.Equal("retry", (await Send("price 30")).ProductAction?.Status);
        handler.Respond = null;
        Assert.Equal("created", (await Send("ok")).ProductAction?.Status);
        Assert.Equal(20m, handler.Price);
        Assert.All(handler.Ids, id => Assert.Equal(start.ProductAction!.Draft!.Id, id));
    }

    [Fact]
    public async Task InvalidSuccessBodiesAndTimeoutLeaveTheOutcomeUnknown()
    {
        var handler = new ProductHandler();
        using var http = Client(handler);
        var config = new ConfigurationManager();
        var client = new PriceWatchClient(http, config, NullLogger<PriceWatchClient>.Instance);
        var draft = new ProductDraft(Guid.NewGuid(), "Book", "https://example.se", "Shop", 20m);
        Assert.IsType<ProductUnavailable>((await client.CreateAsync(draft, Token)).Value);
        Assert.Empty(handler.Ids);
        config["PRICEWATCH_CHAT_KEY"] = "test-key";
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.CreateAsync(draft, new CancellationToken(true)));
        Assert.Empty(handler.Ids);
        handler.Respond = () => new(HttpStatusCode.OK) { Content = new StringContent("not JSON") };
        Assert.IsType<ProductOutcomeUnknown>((await client.CreateAsync(draft, Token)).Value);
        handler.Respond = () => new(HttpStatusCode.OK) { Content = JsonContent.Create(new { id = Guid.NewGuid() }) };
        Assert.IsType<ProductOutcomeUnknown>((await client.CreateAsync(draft, Token)).Value);
        handler.Respond = () => throw new TaskCanceledException();
        Assert.IsType<ProductOutcomeUnknown>((await client.CreateAsync(draft, Token)).Value);
    }

    private static async Task<ChatResponse> ExecuteOkAsync(
        ChatTurnService turns,
        ChatRequest request)
    {
        var result = await turns.ExecuteAsync(request, Token);
        return Assert.IsType<TurnCommitted>(result.Value).Response;
    }

    private static HttpClient Client(ProductHandler handler) => new(handler) { BaseAddress = new("http://localhost/") };

    private static ProductCreationService Service(PersistenceTestFixture fixture, HttpClient http)
    {
        var config = new ConfigurationManager { ["PRICEWATCH_CHAT_KEY"] = "test-key" };
        return new ProductCreationService(fixture.Db, new PriceWatchClient(http, config, NullLogger<PriceWatchClient>.Instance));
    }

    private sealed class ProductHandler : HttpMessageHandler
    {
        public List<Guid> Ids { get; } = [];
        public bool Fail { get; set; }
        public Func<HttpResponseMessage>? Respond { get; set; }
        public decimal Price { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal("test-key", request.Headers.GetValues("X-PriceWatch-Chat").Single());
            var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(token));
            var id = Guid.Parse(form["draft_id"].ToString());
            Ids.Add(id);
            Price = decimal.Parse(form["target_price"].ToString(), System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(["currency", "draft_id", "name", "store", "target_price", "url"], form.Keys.Order(StringComparer.Ordinal));
            if (Fail) throw new HttpRequestException();
            return Respond?.Invoke() ?? new(HttpStatusCode.OK) { Content = JsonContent.Create(new { id }) };
        }
    }
}
