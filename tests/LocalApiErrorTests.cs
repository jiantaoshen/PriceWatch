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
    [InlineData("save-item", "id=item1&name=Test&currency=SEK&listing_revision=1.0&store=Test", 400,
        "Invalid listing revision. Refresh this page and try again.")]
    [InlineData("save-item", "name=Test&currency=123", 400, "Currency must be a three-letter code.")]
    [InlineData("save-item", "name=Test&currency=SEK&id=missing", 404, "Item not found.")]
    [InlineData("archive-item", "id=missing", 404, "Item not found.")]
    [InlineData("delete-item", "id=missing", 404, "Item not found.")]
    [InlineData("delete-item", "id=", 400, "Invalid item ID.")]
    [InlineData("delete-item", "id=item1&id=other", 400, "Invalid item ID.")]
    [InlineData("save-item", "name=Test&currency=SEK&id=item1&listing_revision=999", 409,
        "The store or URL changed. Refresh this page and try again.")]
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
    public async Task ProductListAppliesBothCheckboxesInTheSameRequest()
    {
        using var fixture = new TestDatabase();
        fixture.Db.Execute("""
            UPDATE tracked_items SET archived_at='now',current_price='90',target_price='100';
            INSERT INTO tracked_items(id,item_type,name,currency,current_price,target_price,archived_at,created_at,updated_at)
            VALUES ('active','Product','A','SEK','90','100',NULL,'now','now'),
                   ('above','Product','B','SEK','110','100','now','now','now');
            """);
        await using var app = CreateApp(fixture);
        using var client = await StartAsync(app);
        using var json = JsonDocument.Parse(await client.GetStringAsync("/api/products?filter=archived&filter=below", Token));
        var row = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("item1", row.GetProperty("item").GetProperty("id").GetString());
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
        Assert.Equal("/product", property.Value.GetString());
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
        Assert.DoesNotContain("tracked_items", problem.GetRawText());
    }
}
