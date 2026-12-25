// Composes backend options, inference, persistence, and HTTP endpoints.
using AiAvatar.Backend.Data;
using AiAvatar.Backend.Endpoints;
using AiAvatar.Backend.Infrastructure;
using AiAvatar.Backend.Options;
using AiAvatar.Backend.Services;
using AiAvatar.Backend.Services.Concurrency;
using AiAvatar.Backend.Services.LocalModel;
using AiAvatar.Backend.Services.Persistence;
using AiAvatar.Backend.Services.Products;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.UseUrls(builder.Configuration["urls"] ?? "http://localhost:5191");

builder.Services
    .AddOptions<ChatModelOptions>()
    .Bind(builder.Configuration.GetSection(ChatModelOptions.SectionName))
    .Validate(options => !string.IsNullOrWhiteSpace(options.SystemPrompt),
        "ChatModel:SystemPrompt must be non-empty.")
    .Validate(
        options => options.ContextLength > 0,
        "ChatModel:ContextLength must be greater than zero.")
    .Validate(options => double.IsFinite(options.Temperature) && options.Temperature >= 0,
        "ChatModel:Temperature must be a nonnegative finite value.")
    .Validate(
        options => options.MaxOutputTokens > 0 && options.MaxOutputTokens < options.ContextLength,
        "ChatModel:MaxOutputTokens must be greater than zero and smaller than ContextLength.")
    .Validate(
        options => options.ContextSafetyReserveTokens > 0 &&
                   options.MaxOutputTokens + options.ContextSafetyReserveTokens < options.ContextLength,
        "ChatModel:ContextSafetyReserveTokens must leave room inside ContextLength after the output reserve.")
    .ValidateOnStart();
builder.Services.AddOptions<LLamaSharpOptions>()
    .Bind(builder.Configuration.GetSection(LLamaSharpOptions.SectionName))
    .Validate(options => !string.IsNullOrWhiteSpace(options.ModelPath),
        "LLamaSharp:ModelPath must be configured.")
    .ValidateOnStart();

var configuredDatabase = builder.Configuration.GetConnectionString("AvatarDatabase")
    ?? throw new InvalidOperationException(
        "ConnectionStrings:AvatarDatabase is missing from appsettings.json.");

var sqliteConnection = new SqliteConnectionStringBuilder(configuredDatabase);
if (!Path.IsPathRooted(sqliteConnection.DataSource))
{
    sqliteConnection.DataSource = Path.GetFullPath(
        Path.Combine(builder.Environment.ContentRootPath, sqliteConnection.DataSource));
}

var databaseDirectory = Path.GetDirectoryName(sqliteConnection.DataSource);
if (!string.IsNullOrWhiteSpace(databaseDirectory))
{
    Directory.CreateDirectory(databaseDirectory);
}

sqliteConnection.ForeignKeys = true;

builder.Services.AddDbContext<AvatarDbContext>(options =>
    options.UseSqlite(sqliteConnection.ConnectionString));
builder.Services.AddScoped<IChatTurnRepository, ChatTurnRepository>();
builder.Services.AddScoped<IConversationHistoryReader, ConversationHistoryReader>();
builder.Services.AddScoped<ConversationArchiveReader>();
builder.Services.AddSingleton<ConversationContextPolicy>();
builder.Services.AddSingleton<IChatGenerator, LLamaSharpChatGenerator>();
builder.Services.AddScoped<ChatTurnService>();
builder.Services.AddScoped<ProductCreationService>();
builder.Services.AddHttpClient<PriceWatchClient>(client =>
{
    client.BaseAddress = new Uri("http://127.0.0.1:5057/");
    client.Timeout = TimeSpan.FromSeconds(10);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false });
builder.Services.AddSingleton<ConversationTurnGate>();

builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
    };
});
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("LocalFrontend", policy =>
    {
        policy
            .WithOrigins("http://localhost:3000", "http://127.0.0.1:3000")
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

var app = builder.Build();

// Force construction at startup so an impossible context budget (for example, a system
// prompt that leaves no room for any user message) fails fast as a configuration error.
_ = app.Services.GetRequiredService<ConversationContextPolicy>();

await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<AvatarDbContext>();
    await database.Database.MigrateAsync();
    await database.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
}

app.UseExceptionHandler();
app.UseCors("LocalFrontend");
app.MapHealthEndpoints();
app.MapChatEndpoints();

await app.RunAsync();
