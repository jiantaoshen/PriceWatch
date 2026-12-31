using System.Net;
using System.Net.Http.Json;
using AiAvatar.Backend.Models;
using AiAvatar.Backend.Options;
using AiAvatar.Backend.Services;
using AiAvatar.Backend.Services.Concurrency;
using AiAvatar.Backend.Services.LocalModel;
using AiAvatar.Backend.Services.Persistence;
using AiAvatar.Backend.Services.Products;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;

namespace AiAvatar.Backend.Tests;

public sealed class ExistingProductTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FixedCommandsRunCrudWithoutModelInference()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        var router = new ProductRequestStub(_ => throw new InvalidOperationException("Fixed mode must bypass routing."));
        using var session = new Session(fixture, router) { Mode = "fixed" };

        var create = await session.Send("  @CREATE Notebook https://paperbay.example/item 100 kr");
        Assert.Equal("preview", create.ProductAction?.Status);
        Assert.Equal("Notebook", create.ProductAction?.Draft?.Name);
        Assert.Equal(100m, create.ProductAction?.Draft?.TargetPrice);
        Assert.Empty(session.Writes);
        Assert.Equal("created", (await session.Send("ok", create.ProductAction!.Draft!.Id.ToString())).ProductAction?.Status);

        var singleRead = await session.Send("@read Notebook");
        Assert.Equal("results", singleRead.ProductAction?.Status);
        Assert.Equal("Notebook", Assert.Single(singleRead.ProductAction!.Selection!.Items).Name);
        var read = await session.Send("@read Stadium shoes");
        Assert.Equal("results", read.ProductAction?.Status);
        Assert.Equal("Stadium shoes", session.Searches[^1]["q"].ToString());
        Assert.Equal(2, (await session.Send("next")).ProductAction?.Selection?.Page);
        Assert.Single(session.Writes);

        var update = await session.Send("@update Notebook");
        Assert.Equal("editing", update.ProductAction?.Status);
        Assert.Null(update.ProductAction!.Selection);
        var edit = await session.Send("price -20%");
        Assert.Equal(80m, edit.ProductAction?.Draft?.TargetPrice);
        Assert.Single(session.Writes);
        Assert.Equal("changed", (await session.Send("yes", edit.ProductAction!.Draft!.Id.ToString())).ProductAction?.Status);

        Assert.Equal("selecting", (await session.Send("@delete Stadium shoes")).ProductAction?.Status);
        var delete = await session.Send("2");
        Assert.Equal("preview", delete.ProductAction?.Status);
        Assert.Equal(2, session.Writes.Count);
        Assert.Equal("deleted", (await session.Send("ok", delete.ProductAction!.Draft!.Id.ToString())).ProductAction?.Status);
        Assert.Equal(3, session.Writes.Count);
        Assert.Equal("notebook", session.Writes[1].Fields["id"].ToString());
        Assert.Equal("second", session.Writes[2].Fields["id"].ToString());
        Assert.Equal(0, router.Calls);
    }

    [Theory]
    [InlineData("newitem: Notebook")]
    [InlineData("update: Shoes")]
    [InlineData("delete: Shoes")]
    [InlineData("@readall Shoes")]
    [InlineData("How much are the Stadium shoes now?")]
    public async Task FixedModeAcceptsOnlyTheFourCommandPrefixesForNewRequests(string message)
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        var router = CreateRequestStub();
        using var session = new Session(fixture, router) { Mode = "fixed" };
        var reply = await session.Send(message);
        Assert.Equal("invalid", reply.ProductAction?.Status);
        Assert.Contains("@create, @read, @update or @delete", reply.Content);
        Assert.Equal(0, router.Calls);
        Assert.Empty(session.Searches);
        Assert.Empty(session.Writes);
    }

    [Fact]
    public async Task NaturalLookupReturnsReadOnlyPagesAndLeavesOtherMessagesToChat()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        var lookup = CreateRequestStub();
        using var session = new Session(fixture, lookup);
        var result = await session.Send("How much are the Stadium shoes now?");
        var action = Assert.IsType<ProductAction>(result.ProductAction);
        Assert.Equal("results", action.Status);
        Assert.Null(action.Draft);
        Assert.Contains("Current price: 520 SEK", result.Content);
        Assert.Contains("Target price: 550 SEK", result.Content);
        Assert.Contains("https://stadium.example", result.Content);
        Assert.Contains("Archived", result.Content);
        Assert.DoesNotContain("Reply yes", result.Content);
        var search = Assert.Single(session.Searches);
        Assert.Equal("search", search["intent"].ToString());
        Assert.Equal("Stadium shoes", search["q"].ToString());

        var next = await session.Send("next");
        Assert.Equal(2, next.ProductAction?.Selection?.Page);
        Assert.False(next.ProductAction?.Selection?.HasNext);
        Assert.Equal("Ordinary chat", (await session.Send("ok")).Content);
        Assert.Equal(1, lookup.Calls);
        Assert.Equal("Ordinary chat", (await session.Send("Tell me about price tracking.")).Content);
        Assert.Equal("Ordinary chat", (await session.Send("Set the Stadium shoes target to 450.")).Content);
        Assert.Null((await session.Send("What's the price of an imaginary item?")).ProductAction);
        Assert.Equal(2, session.Searches.Count);
        var missing = await session.Send("What do AirPods Max cost now?");
        Assert.Contains("No matching products. Try asking again", missing.Content);
        Assert.Empty(session.Writes);
    }

    [Theory]
    [InlineData("Please delete the notebook.", null, 1)]
    [InlineData("@delete Notebook", "fixed", 0)]
    public async Task SingleDeleteMatchGoesStraightToConfirmation(string message, string? mode, int lookupCalls)
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        var lookup = CreateRequestStub();
        using var session = new Session(fixture, lookup) { Mode = mode };
        var reply = await session.Send(message);
        var preview = Assert.IsType<ProductAction>(reply.ProductAction);
        Assert.Equal("preview", preview.Status);
        Assert.Equal("notebook", preview.Original?.Id);
        Assert.Null(preview.Selection);
        Assert.DoesNotContain("Which product", reply.Content);
        Assert.Contains("Reply yes or ok to delete", reply.Content);
        Assert.Empty(session.Writes);

        var confirmed = await session.Send("ok", preview.Draft!.Id.ToString());
        Assert.Equal("deleted", confirmed.ProductAction?.Status);
        Assert.Equal(lookupCalls, lookup.Calls);
        var (path, fields) = Assert.Single(session.Writes);
        Assert.Equal("/api/mutations/delete-item", path);
        Assert.Equal("notebook", fields["id"].ToString());
    }

    [Fact]
    public async Task SingleUpdateMatchPreviewsTheRequestedChange()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        using var session = new Session(fixture);
        var reply = await session.Send("Lower the target for the notebook by 20 percent.");
        Assert.Equal("preview", reply.ProductAction?.Status);
        Assert.Equal(80m, reply.ProductAction?.Draft?.TargetPrice);
        Assert.Null(reply.ProductAction!.Selection);
        Assert.Empty(session.Writes);
    }

    [Fact]
    public async Task SingleItemOnTheLastPageStillRequiresSelection()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        using var session = new Session(fixture) { Mode = "fixed" };
        var first = await session.Send("@delete Paged shoes");
        Assert.Equal("selecting", first.ProductAction?.Status);
        Assert.True(first.ProductAction?.Selection?.HasNext);
        var last = await session.Send("next", first.ProductAction!.SelectionId!.Value.ToString());
        Assert.Equal("selecting", last.ProductAction?.Status);
        Assert.Equal("third", Assert.Single(last.ProductAction!.Selection!.Items).Id);
        Assert.False(last.ProductAction.Selection.HasNext);
        Assert.Empty(session.Writes);
    }

    [Fact]
    public async Task ExplicitArchivedRequestKeepsItsScopeOnSubsequentPages()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        using var session = new Session(fixture);
        await session.Send("How much are the archived shoes?");
        await session.Send("next");
        Assert.Equal(2, session.Searches.Count);
        Assert.All(session.Searches, search => Assert.Equal("1", search["archived_only"].ToString()));
        Assert.Empty(session.Writes);
    }

    [Fact]
    public async Task ChangeRequiresSelectionEditsAndConfirmationOfTheLatestPreview()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        using var session = new Session(fixture);
        var choices = await session.Send("I'd like to edit the shoes.");
        Assert.Contains("Stadium", choices.Content);
        Assert.Equal("selecting", (await session.Send("yes")).ProductAction?.Status);
        Assert.Equal("selecting", (await session.Send("3")).ProductAction?.Status);
        fixture.Db.ChangeTracker.Clear();
        Assert.Equal("editing", (await session.Send("2")).ProductAction?.Status);
        Assert.Equal("editing", (await session.Send("ok")).ProductAction?.Status);
        var first = await session.Send("price -20%");
        Assert.Equal(440m, first.ProductAction?.Draft?.TargetPrice);
        await session.Send("currency EUR");
        await session.Send("name: New shoes");
        var latest = await session.Send("https://gear.example/item-42");
        Assert.Equal("gear", latest.ProductAction?.Draft?.Store);
        await session.Send("yes", first.ProductAction!.Draft!.Id.ToString());
        await session.Send("yes!");
        await session.Send("sure");
        Assert.Empty(session.Writes);
        var turnId = Guid.NewGuid();
        var previewId = latest.ProductAction!.Draft!.Id.ToString();
        var saved = await session.Send(" OK ", previewId, turnId);
        Assert.Equal("changed", saved.ProductAction?.Status);
        Assert.Equal(saved, await session.Send(" OK ", previewId, turnId));
        var (path, write) = Assert.Single(session.Writes);
        Assert.Equal("/api/mutations/save-item", path);
        Assert.Equal("second", write["id"].ToString());
        Assert.Equal("v2", write["version"].ToString());
        Assert.Equal("New shoes", write["name"].ToString());
        Assert.Equal("EUR", write["currency"].ToString());
        Assert.Equal("https://gear.example/item-42", write["url"].ToString());
        Assert.Equal(440m, decimal.Parse(write["target_price"].ToString(), System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task DeleteCannotRunOnSearchSelectionCancellationOrAnOldPreview()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        using var session = new Session(fixture);
        Assert.Equal("invalid", (await session.Send("Delete a product.")).ProductAction?.Status);
        Assert.Equal("invalid", (await session.Send("Delete the missing shoes.")).ProductAction?.Status);
        await session.Send("Please delete the shoes.");
        var first = await session.Send("1");
        Assert.Contains("cannot be undone", first.Content);
        foreach (var phrase in new[] { "confirm", "delete", "yes please", "yes.", "ok!", "okay", "y" })
            Assert.Equal("preview", (await session.Send(phrase)).ProductAction?.Status);
        Assert.Equal("cancelled", (await session.Send("cancel")).ProductAction?.Status);
        await session.Send("I'd like to edit the shoes.");
        await session.Send("1");
        await session.Send("price 99");
        await session.Send("cancel");
        await session.Send("Please delete the shoes.");
        var second = await session.Send("2");
        Assert.Contains("Archived", second.Content);
        await session.Send("ok", first.ProductAction!.Draft!.Id.ToString());
        Assert.Empty(session.Writes);
        var saved = await session.Send("YES", second.ProductAction!.Draft!.Id.ToString());
        Assert.Equal("deleted", saved.ProductAction?.Status);
        Assert.Equal("delete", saved.ProductAction?.Operation);
        var (path, write) = Assert.Single(session.Writes);
        Assert.Equal("/api/mutations/delete-item", path);
        Assert.Equal("second", write["id"].ToString());
        Assert.False(write.ContainsKey("name"));
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, "invalid")]
    [InlineData(HttpStatusCode.NotFound, "invalid")]
    [InlineData(HttpStatusCode.InternalServerError, "unknown")]
    public async Task FailedDeleteDoesNotLeaveAConfirmableDraft(HttpStatusCode status, string expected)
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        using var session = new Session(fixture) { WriteStatus = status };
        await session.Send("Please delete the shoes.");
        await session.Send("1");
        var reply = await session.Send("ok");
        Assert.Equal(expected, reply.ProductAction?.Status);
        Assert.Null(reply.ProductAction?.Draft);
        Assert.Single(session.Writes);
    }

    [Fact]
    public async Task InitialChangeIsAppliedOnlyAfterSelectingFromTheVisibleList()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        var router = CreateRequestStub();
        using var session = new Session(fixture, router);
        var choices = await session.Send("Lower the target for the shoes by 20 percent.");
        var listId = choices.ProductAction?.SelectionId;
        Assert.NotNull(listId);
        var stale = await session.Send("2", Guid.NewGuid().ToString());
        Assert.Equal("selecting", stale.ProductAction?.Status);
        Assert.Contains("candidate list changed", stale.Content);
        Assert.Empty(session.Writes);

        var preview = await session.Send("2", listId.Value.ToString());
        Assert.Equal("preview", preview.ProductAction?.Status);
        Assert.Equal(440m, preview.ProductAction?.Draft?.TargetPrice);
        Assert.Equal("second", preview.ProductAction?.Original?.Id);
        Assert.Empty(session.Writes);
        await session.Send("yes", preview.ProductAction!.Draft!.Id.ToString());
        Assert.Equal("second", Assert.Single(session.Writes).Fields["id"].ToString());
        Assert.Equal(1, router.Calls);
    }

    [Fact]
    public async Task UnsupportedInitialParametersDoNotProduceAConfirmableEdit()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        using var session = new Session(fixture);
        var choices = await session.Send("Set the target for the shoes to 99.");
        var preview = await session.Send("2", choices.ProductAction!.SelectionId!.Value.ToString());
        Assert.Equal("editing", preview.ProductAction?.Status);
        Assert.Equal(550m, preview.ProductAction?.Draft?.TargetPrice);
        Assert.Equal("editing", (await session.Send("yes")).ProductAction?.Status);
        Assert.Empty(session.Writes);
    }

    private sealed class Session : HttpMessageHandler
    {
        private readonly ChatTurnService turns;
        private readonly HttpClient http;
        private Guid? conversation;
        public List<(string Path, Dictionary<string, StringValues> Fields)> Writes { get; } = [];
        public List<Dictionary<string, StringValues>> Searches { get; } = [];
        public string? Mode { get; init; }
        public HttpStatusCode WriteStatus { get; init; } = HttpStatusCode.OK;

        public Session(PersistenceTestFixture fixture, IChatGenerator? generator = null)
        {
            generator ??= CreateRequestStub();
            http = new HttpClient(this, disposeHandler: false) { BaseAddress = new Uri("http://localhost/") };
            var config = new ConfigurationManager { ["PRICEWATCH_CHAT_KEY"] = "test-key" };
            var client = new PriceWatchClient(http, config, NullLogger<PriceWatchClient>.Instance);
            turns = new ChatTurnService(generator, new ChatTurnRepository(fixture.Db),
                new ConversationHistoryReader(fixture.Db, new ConversationContextPolicy(
                    Microsoft.Extensions.Options.Options.Create(new ChatModelOptions()))),
                new ConversationTurnGate(), new ProductCommandService(fixture.Db, client, generator));
        }

        public async Task<ChatResponse> Send(string text, string? visible = null, Guid? turn = null)
        {
            var result = await turns.ExecuteAsync(new(conversation, turn ?? Guid.NewGuid(), text, visible, Mode), Token);
            var reply = Assert.IsType<TurnCommitted>(result.Value).Response;
            conversation = reply.ConversationId;
            return reply;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath;
            Assert.Equal("test-key", request.Headers.GetValues("X-PriceWatch-Chat").Single());
            var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(token));
            if (path == "/internal/chat/products")
            {
                Searches.Add(form);
                var intent = form["intent"].ToString();
                var archived = intent is "delete" or "search" ? "now" : null;
                var query = form["q"].ToString();
                var firstPage = form["page"] == "1";
                TrackedProduct[] items = query switch
                {
                    "missing" or "AirPods Max" => [],
                    "Notebook" or "notebook" =>
                        [new("notebook", "Notebook", "https://paperbay.example/item", "Paperbay", 100, "SEK", null, 0, "v1")],
                    "Paged shoes" when !firstPage => [new("third", "Shoes", null, "Paperbay", null, "SEK", null, 0, "v1")],
                    _ => [
                        new("first", "Shoes", null, "Amazon", null, "SEK", null, 0, "v1"),
                        new("second", "Shoes", "https://stadium.example", "Stadium", 550, "SEK", archived, 2, "v2", 520),
                    ],
                };
                var hasNext = firstPage && (query == "Paged shoes" || (intent == "search" && items.Length > 1));
                return new(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { items, hasNext }),
                };
            }
            Writes.Add((path, form));
            var id = form.TryGetValue("draft_id", out var draftId) ? draftId : form["id"];
            var redirect = path == "/api/mutations/delete-item" ? "/product" : $"/items/{id}";
            return new(WriteStatus) { Content = JsonContent.Create(new { redirect }) };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) http.Dispose();
            base.Dispose(disposing);
        }
    }

    private static ProductRequestStub CreateRequestStub() => new(text => text switch
    {
        "How much are the Stadium shoes now?" => new("search", "Stadium shoes"),
        "How much are the archived shoes?" => new("search", "shoes", ArchivedOnly: true),
        "What do AirPods Max cost now?" => new("search", "AirPods Max"),
        "What's the price of an imaginary item?" => new("search", "Invented model"),
        "Please delete the shoes." => new("delete", "shoes"),
        "Please delete the notebook." => new("delete", "notebook"),
        "Delete a product." => new("delete"),
        "Delete the missing shoes." => new("delete", "missing"),
        "I'd like to edit the shoes." => new("change", "shoes"),
        "Lower the target for the shoes by 20 percent." => new("change", "shoes", TargetPrice: new("decrease_percentage", "20")),
        "Lower the target for the notebook by 20 percent." => new("change", "notebook", TargetPrice: new("decrease_percentage", "20")),
        "Set the target for the shoes to 99." => new("change", "shoes", TargetPrice: new("set", "59")),
        _ => null,
    });
}
