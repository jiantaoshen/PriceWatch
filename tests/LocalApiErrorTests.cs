using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;

namespace PriceWatch.Scheduler.Tests;

public sealed class LocalApiErrorTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("unknown", "", 404, "Unknown operation.")]
    [InlineData("save-item", "currency=SEK", 400, "Required text is empty or too long.")]
    [InlineData("save-item", "name=Test&currency=SEK&target_price=wrong", 400, "Invalid price.")]
    [InlineData("add-price", "item_id=item1&source_id=1&price=-1", 400, "Invalid price.")]
    [InlineData("replace-source", "item_id=item1&current_source_id=1.0&store=Test", 400,
        "Invalid current source. Refresh this page and try again.")]
    [InlineData("save-item", "name=Test&currency=123", 400, "Currency must be a three-letter code.")]
    [InlineData("save-item", "name=Test&currency=SEK&id=missing", 404, "Item not found.")]
    [InlineData("archive-item", "id=missing", 404, "Item not found.")]
    [InlineData("delete-item", "id=missing", 404, "Item not found.")]
    [InlineData("delete-item", "id=", 400, "Invalid item ID.")]
    [InlineData("delete-item", "id=item1&id=other", 400, "Invalid item ID.")]
    [InlineData("archive-source", "item_id=item1&source_id=999", 404, "Source not found.")]
    [InlineData("save-item", "name=Test&currency=SEK&id=item1&current_source_id=999", 409,
        "The current source changed. Refresh this page and try again.")]
    public async Task MutationErrorsPreserveClientMessages(string operation, string form, int status, string message)
    {
        using var fixture = new TestDatabase();
        await using var app = CreateApp(fixture);
        using var client = await StartAsync(app);
        using var body = new StringContent(form, Encoding.UTF8, "application/x-www-form-urlencoded");
        using var response = await client.PostAsync($"/api/mutations/{operation}", body, Token);
        await AssertErrorAsync(response, (HttpStatusCode)status, message);
    }

    [Fact]
    public async Task OlderTrackerServesOriginalPricesWithoutChangingTheDatabase()
    {
        using var fixture = new TestDatabase();
        fixture.Save(119);
        fixture.Db.Execute("""
            ALTER TABLE tracked_items ADD COLUMN unit TEXT DEFAULT 'kg';
            ALTER TABLE tracked_items ADD COLUMN comparison_quantity TEXT DEFAULT '0.5';
            ALTER TABLE tracked_items ADD COLUMN current_unit_price TEXT DEFAULT '238';
            ALTER TABLE item_sources ADD COLUMN default_quantity TEXT DEFAULT '0.5';
            ALTER TABLE price_history ADD COLUMN quantity TEXT DEFAULT '0.5';
            ALTER TABLE price_history ADD COLUMN unit_price TEXT DEFAULT '238';
            ALTER TABLE best_price_states RENAME COLUMN price TO unit_price;
            ALTER TABLE price_alert_events RENAME COLUMN price TO unit_price;
            ALTER TABLE price_alert_events RENAME COLUMN target_price TO target_unit_price;
            UPDATE tracked_items SET target_price='120.0000';
            UPDATE best_price_states SET unit_price='238';
            INSERT INTO price_alert_events(item_id,best_price_state_id,unit_price,target_unit_price,status,created_at)
            SELECT item_id,id,unit_price,'240','Sent','now' FROM best_price_states;
            """);
        fixture.Db.Dispose();
        var original = await File.ReadAllBytesAsync(fixture.Path, Token);
        await using var app = CreateApp(fixture);
        using var client = await StartAsync(app);
        using var item = JsonDocument.Parse(await client.GetStringAsync("/api/items/item1", Token));
        var details = item.RootElement;
        Assert.False(details.GetProperty("item").TryGetProperty("comparison_quantity", out _));
        Assert.False(details.GetProperty("item").TryGetProperty("unit", out _));
        Assert.False(details.GetProperty("item").TryGetProperty("current_unit_price", out _));
        Assert.False(details.GetProperty("sources")[0].TryGetProperty("default_quantity", out _));
        Assert.Equal("119.0000", details.GetProperty("bestHistory")[0].GetProperty("price").GetString());
        using var alerts = JsonDocument.Parse(await client.GetStringAsync("/api/notifications", Token));
        var alert = alerts.RootElement.GetProperty("items")[0];
        Assert.Equal("119.0000", alert.GetProperty("price").GetString());
        Assert.Equal(JsonValueKind.Null, alert.GetProperty("target_price").ValueKind);
        using var body = new FormUrlEncodedContent(new Dictionary<string, string> { ["id"] = "item1" });
        using var write = await client.PostAsync("/api/mutations/archive-item", body, Token);
        await AssertErrorAsync(write, HttpStatusCode.Conflict, PriceDatabase.ReadOnlyMessage);
        var runner = new ScrapeRunner((_, _) => throw new InvalidOperationException("Unexpected fetch"),
            _ => throw new InvalidOperationException("Unexpected notification"));
        Assert.Equal(2, await runner.RunAsync(fixture.Path, TextWriter.Null, TextWriter.Null));
        Assert.Equal(original, await File.ReadAllBytesAsync(fixture.Path, Token));
    }

    [Fact]
    public async Task SuccessfulMutationReturnsOnlyRedirect()
    {
        using var fixture = new TestDatabase();
        await using var app = CreateApp(fixture);
        using var client = await StartAsync(app);
        using var body = new FormUrlEncodedContent(new Dictionary<string, string> { ["id"] = "item1" });
        using var response = await client.PostAsync("/api/mutations/archive-item", body, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        var property = Assert.Single(json.RootElement.EnumerateObject());
        Assert.Equal("redirect", property.Name);
        Assert.Equal("/", property.Value.GetString());
        Assert.NotNull(fixture.Db.Scalar("SELECT archived_at FROM tracked_items WHERE id='item1'"));
    }

    [Fact]
    public async Task OversizedChunkedFormPreservesPayloadTooLargeResponse()
    {
        using var fixture = new TestDatabase();
        await using var app = CreateApp(fixture);
        using var client = await StartAsync(app);
        // Force Kestrel to enforce the limit during the read, after the Content-Length check.
        client.DefaultRequestHeaders.TransferEncodingChunked = true;
        using var body = new StringContent("name=" + new string('a', 32768), Encoding.UTF8, "application/x-www-form-urlencoded");
        using var response = await client.PostAsync("/api/mutations/save-item", body, Token);
        await AssertErrorAsync(response, HttpStatusCode.RequestEntityTooLarge, "Request too large.");
    }

    [Fact]
    public async Task ExcessiveFormFieldsReturnBadRequest()
    {
        using var fixture = new TestDatabase();
        await using var app = CreateApp(fixture);
        using var client = await StartAsync(app);
        using var body = new StringContent(string.Join('&', Enumerable.Repeat("x=1", 1025)),
            Encoding.UTF8, "application/x-www-form-urlencoded");
        using var response = await client.PostAsync("/api/mutations/save-item", body, Token);
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "Invalid form data.");
    }

    [Fact]
    public async Task DatabaseErrorsOnReadsAndWritesReturnOnlyGenericServerErrors()
    {
        using var fixture = new TestDatabase();
        await using var app = CreateApp(fixture);
        using var client = await StartAsync(app);
        fixture.Db.Execute("ALTER TABLE tracked_items RENAME TO unavailable_items");

        using var body = new FormUrlEncodedContent(new Dictionary<string, string> { ["id"] = "item1" });
        using var write = await client.PostAsync("/api/mutations/archive-item", body, Token);
        using var read = await client.GetAsync("/api/items/item1", Token);
        await AssertErrorAsync(write, HttpStatusCode.InternalServerError, "An unexpected server error occurred.");
        await AssertErrorAsync(read, HttpStatusCode.InternalServerError, "An unexpected server error occurred.");
    }

    private static WebApplication CreateApp(TestDatabase fixture)
    {
        var root = Path.GetDirectoryName(fixture.Path)!;
        var scheduler = new ScheduleManager(root, _ => Task.CompletedTask);
        return LocalApi.Build(root, scheduler, port: 0, databasePath: fixture.Path);
    }

    private static async Task<HttpClient> StartAsync(WebApplication app)
    {
        await app.StartAsync(Token);
        var origin = Assert.Single(app.Urls);
        var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri(origin) };
        client.DefaultRequestHeaders.Add("Origin", origin);
        return client;
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string message)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = json.RootElement;
        Assert.Equal((int)status, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("title").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
        Assert.Equal(message, problem.GetProperty("detail").GetString());
        Assert.False(problem.TryGetProperty("error", out _));
        Assert.DoesNotContain("tracked_items", problem.GetRawText());
    }
}
