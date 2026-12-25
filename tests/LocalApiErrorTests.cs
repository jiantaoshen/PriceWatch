using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;

namespace PriceWatch.Scheduler.Tests;

public sealed class LocalApiErrorTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("save-item", "name=Test&currency=123", 400, "Currency must be a three-letter code.")]
    [InlineData("save-item", "name=Test&currency=SEK&id=missing", 404, "Item not found.")]
    [InlineData("archive-item", "id=missing", 404, "Item not found.")]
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
        var scheduler = new ScheduleManager(root, () => Task.CompletedTask);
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
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        var error = Assert.Single(json.RootElement.EnumerateObject());
        Assert.Equal("error", error.Name);
        Assert.Equal(message, error.Value.GetString());
    }
}
