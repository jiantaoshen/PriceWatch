using System.Text.Json;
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
        var request = new ChatRequest(null, Guid.NewGuid(), "newitem: https://example.se Notebook price 20");

        var first = await PostChatAsync(app, request);
        var retry = await PostChatAsync(app, request);

        Assert.Equal(StatusCodes.Status200OK, first.Status);
        Assert.Equal(first.Status, retry.Status);
        Assert.Contains("Notebook", first.Body.GetProperty("content").GetString());
        Assert.Equal(JsonValueKind.Null, first.Body.GetProperty("telemetry").ValueKind);
        Assert.Equal("preview", first.Body.GetProperty("productAction").GetProperty("status").GetString());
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
        builder.Services.AddSingleton<ProductCreationService>();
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

    private sealed class TestChatGenerator : IChatGenerator
    {
        public Task<ChatReply> GenerateReplyAsync(
            Guid? conversationId, IReadOnlyList<ChatMessage> messages, CancellationToken cancellationToken) =>
            Task.FromResult(PersistenceTestFixture.Result("answer"));

        public void ConfirmConversation(Guid promptCacheTicket, Guid conversationId) { }
        public void InvalidateConversation(Guid conversationId) { }
        public (string? ModelName, string Message) GetModelStatus() => ("test-model", "ready");
    }
}
