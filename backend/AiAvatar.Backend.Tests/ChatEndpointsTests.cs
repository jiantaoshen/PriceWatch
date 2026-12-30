using System.Text.Json;
using AiAvatar.Backend.Data.Entities;
using AiAvatar.Backend.Endpoints;
using AiAvatar.Backend.Models;
using AiAvatar.Backend.Services;
using AiAvatar.Backend.Services.Concurrency;
using AiAvatar.Backend.Services.LocalModel;
using AiAvatar.Backend.Services.Persistence;
using AiAvatar.Backend.Services.Products;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace AiAvatar.Backend.Tests;

public sealed class ChatEndpointsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task InvalidTurnReturnsProblemDetails()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        await using var app = CreateApp(fixture);
        var (status, problem) = await PostChatAsync(app, new(null, Guid.NewGuid(), " "));
        Assert.Equal(400, status);
        Assert.Equal(400, problem.GetProperty("status").GetInt32());
        Assert.Equal("Message must be non-empty.", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task UnknownChatModeReturnsBadRequest()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        await using var app = CreateApp(fixture);
        var (status, problem) = await PostChatAsync(app, new(null, Guid.NewGuid(), "hello", Mode: "legacy"));
        Assert.Equal(400, status);
        Assert.Equal("Mode must be natural or fixed.", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task PostChat_CommittedTurnReturnsReplyAtRoot()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        await using var app = CreateApp(fixture);
        var request = new ChatRequest(null, Guid.NewGuid(), "hello");

        var (status, body) = await PostChatAsync(app, request);

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.NotEqual(Guid.Empty, body.GetProperty("conversationId").GetGuid());
        Assert.NotEqual(Guid.Empty, body.GetProperty("assistantMessageId").GetGuid());
        Assert.Equal("answer", body.GetProperty("content").GetString());
        Assert.False(body.TryGetProperty("decision", out _));
        Assert.Equal("test-model", body.GetProperty("telemetry").GetProperty("model").GetString());
    }

    [Fact]
    public async Task PostChat_ProductPreviewReturnsTextAndDraftOnReplay()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        await using var app = CreateApp(fixture);
        var request = new ChatRequest(null, Guid.NewGuid(), "Track Notebook at https://example.se, for 20 kr.");

        var first = await PostChatAsync(app, request);
        var retry = await PostChatAsync(app, request);

        Assert.Equal(StatusCodes.Status200OK, first.Status);
        Assert.Equal(first.Status, retry.Status);
        Assert.Contains("Notebook", first.Body.GetProperty("content").GetString());
        Assert.Equal(JsonValueKind.Null, first.Body.GetProperty("telemetry").ValueKind);
        Assert.Equal("preview", first.Body.GetProperty("productAction").GetProperty("status").GetString());
        Assert.Equal("https://example.se",
            first.Body.GetProperty("productAction").GetProperty("draft").GetProperty("url").GetString());
        Assert.True(JsonElement.DeepEquals(first.Body, retry.Body));
    }

    [Fact]
    public async Task PostChat_ReusedTurnIdWithDifferentMessageReturnsConflict()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        await using var app = CreateApp(fixture);
        var request = new ChatRequest(null, Guid.NewGuid(), "original");
        var first = await PostChatAsync(app, request);
        Assert.Equal(StatusCodes.Status200OK, first.Status);

        var (status, body) = await PostChatAsync(app, request with { Message = "different" });

        Assert.Equal(StatusCodes.Status409Conflict, status);
        Assert.Equal(status, body.GetProperty("status").GetInt32());
        Assert.Contains(request.TurnId.ToString(), body.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task PostChat_MissingConversationReturnsNotFound()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        await using var app = CreateApp(fixture);
        var conversationId = Guid.NewGuid();

        var (status, body) = await PostChatAsync(app, new(conversationId, Guid.NewGuid(), "hello"));

        Assert.Equal(StatusCodes.Status404NotFound, status);
        Assert.Equal(status, body.GetProperty("status").GetInt32());
        Assert.Contains(conversationId.ToString(), body.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task ArchivePaginatesTiedTimestampsAndReportsTheLastFullPage()
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        await using var app = CreateApp(fixture);
        var now = DateTime.UtcNow;
        var conversations = Enumerable.Range(1, 60).Select(i => new ConversationEntity
        {
            Id = Guid.Parse($"00000000-0000-0000-0000-{i:D12}"),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        }).ToArray();
        conversations[0].UpdatedAtUtc = now.AddMinutes(1);
        conversations[0].Messages.Add(PersistenceTestFixture.Message(conversations[0].Id, Guid.NewGuid(), "user", "Hi", now));
        fixture.Db.Conversations.AddRange(conversations);
        await fixture.Db.SaveChangesAsync(Token);

        var first = await GetArchiveAsync(app, "", 200);
        var second = await GetArchiveAsync(app, "?page=2", 200);
        Assert.Equal(1, first.GetProperty("page").GetInt32());
        Assert.True(first.GetProperty("hasNext").GetBoolean());
        Assert.Equal(2, second.GetProperty("page").GetInt32());
        Assert.False(second.GetProperty("hasNext").GetBoolean());
        var items = first.GetProperty("items");
        Assert.Equal(30, items.GetArrayLength());
        Assert.Equal(conversations[0].Id, items[0].GetProperty("id").GetGuid());
        Assert.Equal(1, items[0].GetProperty("messageCount").GetInt32());
        var ids = items.EnumerateArray().Concat(second.GetProperty("items").EnumerateArray())
            .Select(item => item.GetProperty("id").GetGuid());
        Assert.Equal(conversations.OrderByDescending(c => c.UpdatedAtUtc).ThenByDescending(c => c.Id).Select(c => c.Id), ids);

        var empty = await GetArchiveAsync(app, "?page=3", 200);
        Assert.Empty(empty.GetProperty("items").EnumerateArray());
        Assert.False(empty.GetProperty("hasNext").GetBoolean());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public async Task ArchiveRejectsInvalidOffsets(int page)
    {
        await using var fixture = await PersistenceTestFixture.CreateAsync(Token);
        await using var app = CreateApp(fixture);
        var error = await GetArchiveAsync(app, $"?page={page}", 400);
        Assert.Equal(400, error.GetProperty("status").GetInt32());
        Assert.Equal("Invalid conversation page.", error.GetProperty("detail").GetString());
    }

    private static async Task<JsonElement> GetArchiveAsync(WebApplication app, string query, int expectedStatus)
    {
        const string path = "/api/conversations";
        var route = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>().Single(endpoint => endpoint.RoutePattern.RawText == path);
        var context = new DefaultHttpContext { RequestServices = app.Services, RequestAborted = Token };
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = path;
        context.Request.QueryString = new QueryString(query);
        using var output = new MemoryStream();
        context.Response.Body = output;
        await route.RequestDelegate!(context);
        Assert.Equal(expectedStatus, context.Response.StatusCode);
        return JsonSerializer.Deserialize<JsonElement>(output.ToArray());
    }

    private static WebApplication CreateApp(PersistenceTestFixture fixture)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddSingleton(fixture.Db);
        builder.Services.AddSingleton<ConversationContextPolicy>();
        builder.Services.AddSingleton<ConversationTurnGate>();
        builder.Services.AddSingleton<ConversationArchiveReader>();
        builder.Services.AddSingleton<IChatTurnRepository, ChatTurnRepository>();
        builder.Services.AddSingleton<IConversationHistoryReader, ConversationHistoryReader>();
        builder.Services.AddSingleton<IChatGenerator, TestChatGenerator>();
        builder.Services.AddHttpClient<PriceWatchClient>();
        builder.Services.AddSingleton<ProductCommandService>();
        builder.Services.AddSingleton<ChatTurnService>();
        var app = builder.Build();
        app.MapChatEndpoints();
        return app;
    }

    // Exercise the mapped handler and ASP.NET JSON serialization without opening a listening port.
    private static async Task<(int Status, JsonElement Body)> PostChatAsync(WebApplication app, ChatRequest request)
    {
        var route = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>().Single(endpoint => endpoint.RoutePattern.RawText == "/api/chat");
        var context = new DefaultHttpContext { RequestServices = app.Services, RequestAborted = Token };
        context.Features.Set<IHttpRequestBodyDetectionFeature>(new RequestWithBody());
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/chat";
        context.Request.ContentType = "application/json";
        using var input = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(request, JsonSerializerOptions.Web));
        context.Request.Body = input;
        context.Request.ContentLength = input.Length;
        using var output = new MemoryStream();
        context.Response.Body = output;

        await route.RequestDelegate!(context);

        return (context.Response.StatusCode, JsonSerializer.Deserialize<JsonElement>(output.ToArray()));
    }

    private sealed class RequestWithBody : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }

    private sealed class TestChatGenerator : IChatGenerator, IProductRequestExtractor
    {
        public Task<ProductRequestIntent?> ExtractRequestAsync(string text, CancellationToken token) =>
            Task.FromResult<ProductRequestIntent?>(text == "Track Notebook at [URL] for 20 kr."
                ? new("create", Name: "Notebook", TargetPrice: new("set", "20"), Currency: "kr")
                : null);

        public Task<ChatReply> GenerateReplyAsync(
            Guid? conversationId, IReadOnlyList<ChatMessage> messages, CancellationToken cancellationToken) =>
            Task.FromResult(PersistenceTestFixture.Result("answer"));

        public void ConfirmConversation(Guid promptCacheTicket, Guid conversationId) { }
        public void InvalidateConversation(Guid conversationId) { }
        public (string? ModelName, string Message) GetModelStatus() => ("test-model", "ready");
    }
}
