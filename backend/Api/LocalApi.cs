using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;

namespace PriceWatch.Scheduler;

internal static class LocalApi
{
    public const int Port = 5057;
    private const int FormLimit = 32_768;
    private const int ScheduleLimit = 2_048;

    public static WebApplication Build(string root, WorkerClient worker, int port = Port)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = root });
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(IPAddress.Loopback, port);
            options.Limits.MaxRequestBodySize = FormLimit;
        });
        var app = builder.Build();
        var database = ScrapeLauncher.GetDatabasePath(root, Environment.GetEnvironmentVariable("PRICEWATCH_SQLITE_PATH"));
        PriceDatabase.EnsureCreated(database);
        const string chatRoute = "/internal/chat/products";
        var chatKey = Environment.GetEnvironmentVariable("PRICEWATCH_CHAT_KEY");
        var scheduler = new ScheduleManager(root, worker);
        var scheduleWrites = new SemaphoreSlim(1);

        app.Use(async (context, next) =>
        {
            var request = context.Request;
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            if (request.Host.Host is not ("127.0.0.1" or "localhost")
                || context.Connection.RemoteIpAddress is not { } address || !IPAddress.IsLoopback(address)
                || request.Headers.TryGetValue("X-Forwarded-Host", out var forwardedHost)
                    && !string.Equals(forwardedHost.ToString(), request.Host.Value, StringComparison.OrdinalIgnoreCase))
            {
                await Error("PriceWatch can only be accessed on localhost.", 403).ExecuteAsync(context);
                return;
            }

            var post = HttpMethods.IsPost(request.Method);
            if (!post && !HttpMethods.IsGet(request.Method))
            {
                await Error("Method not allowed.", 405).ExecuteAsync(context);
                return;
            }
            if (post && request.Path == chatRoute)
            {
                if (string.IsNullOrEmpty(chatKey) || request.Headers.ContainsKey("Origin")
                    || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(chatKey),
                        Encoding.UTF8.GetBytes(request.Headers["X-PriceWatch-Chat"].ToString())))
                {
                    await Error("Chat access denied.", 403).ExecuteAsync(context);
                    return;
                }
            }
            else if (post)
            {
                var origin = $"http://{request.Host.Value}";
                var fetchSite = request.Headers["Sec-Fetch-Site"].ToString();
                if (!string.Equals(request.Headers.Origin.ToString(), origin, StringComparison.OrdinalIgnoreCase)
                    || fetchSite is not ("" or "same-origin" or "none"))
                {
                    await Error("Cross-origin operations are blocked.", 403).ExecuteAsync(context);
                    return;
                }
                var limit = request.Path.Equals("/api/scheduler", StringComparison.OrdinalIgnoreCase) ? ScheduleLimit : FormLimit;
                if (request.ContentLength > limit)
                {
                    await Error("Request too large.", 413).ExecuteAsync(context);
                    return;
                }
                if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
                    size.MaxRequestBodySize = limit;
            }

            try { await next(context); }
            catch (BadHttpRequestException error) when (!context.Response.HasStarted)
            {
                await Error(error.StatusCode == 413 ? "Request too large." : error.Message, error.StatusCode)
                    .ExecuteAsync(context);
            }
            catch (Exception error) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
            {
                var mutation = post && request.Path.StartsWithSegments("/api/mutations");
                if (!mutation)
                    app.Logger.LogError(error, "PriceWatch API request failed for {Path}", request.Path);
                await Error(error.Message, mutation ? 400 : 500).ExecuteAsync(context);
            }
        });

        app.MapGet("/api/capabilities", () => Results.Json(new { scheduler = SchedulerAvailable() }));
        app.MapGet("/api/products", (HttpRequest request) =>
            Read(query => query.Products(Parameter(request, "filter"), Parameter(request, "q"),
                Parameter(request, "sort"), Parameter(request, "page"))));
        app.MapGet("/api/items/{id}", (string id) => Read(query => query.Item(id)));
        app.MapGet("/api/items/{id}/history", (HttpRequest request, string id) =>
            Read(query => query.ItemHistory(id, Parameter(request, "page"))));
        app.MapGet("/api/runs", (HttpRequest request) =>
            Read(query => query.Runs(Parameter(request, "id"), Parameter(request, "page"), Parameter(request, "resultsPage"))));
        app.MapGet("/api/notifications", (HttpRequest request) => Read(query => query.Alerts(Parameter(request, "page"))));
        app.MapPost(chatRoute, async (HttpRequest request) =>
        {
            // Require the exact path checked above, including when routing accepts a trailing slash.
            if (request.Path != chatRoute) return Error("Chat access denied.", 403);
            if (MediaType(request) != "application/x-www-form-urlencoded") return Error("Expected form data.", 415);
            var form = await request.ReadFormAsync(request.HttpContext.RequestAborted);
            using var db = OpenDatabase();
            try { return Results.Json(new { id = new PriceMutations(db).CreateFromChat(form) }); }
            catch (ArgumentException error) { return Error(error.Message, 400); }
        });
        app.MapPost("/api/mutations/{operation}", async (HttpRequest request, string operation) =>
        {
            if (MediaType(request) != "application/x-www-form-urlencoded")
                return Error("Expected form data.", 415);
            var form = await request.ReadFormAsync(request.HttpContext.RequestAborted);
            using var db = OpenDatabase();
            var redirect = new PriceMutations(db).Apply(operation, form);
            return redirect is null ? Error("Unknown operation.", 404) : Results.Json(new { redirect });
        });
        app.MapGet("/api/scheduler", async () =>
        {
            if (!SchedulerAvailable()) return Error("Windows Task Scheduler is unavailable.", 501);
            return Results.Json(await scheduler.ExecuteAsync(new("status")));
        });
        app.MapPost("/api/scheduler", async (HttpRequest request) =>
        {
            if (!SchedulerAvailable()) return Error("Windows Task Scheduler is unavailable.", 501);
            if (MediaType(request) != "application/json") return Error("Expected JSON request.", 415);
            ScheduleCommand command;
            try
            {
                using var body = await JsonDocument.ParseAsync(request.Body, cancellationToken: request.HttpContext.RequestAborted);
                command = ReadScheduleCommand(body.RootElement);
            }
            catch (Exception error) when (error is JsonException or ArgumentException)
            {
                return Error(error is JsonException ? "Invalid JSON body." : error.Message, 400);
            }

            await scheduleWrites.WaitAsync(request.HttpContext.RequestAborted);
            try { return Results.Json(await scheduler.ExecuteAsync(command)); }
            finally { scheduleWrites.Release(); }
        });
        app.MapPost("/api/notifications/test", async () =>
        {
            try
            {
                await WindowsNotification.SendAsync(WindowsNotification.TestItems);
                return Results.Json(new { redirect = "/notifications?message=sent" });
            }
            catch (Exception error)
            {
                app.Logger.LogError(error, "Windows notification test failed");
                return Results.Json(new { redirect = "/notifications?message=error" });
            }
        });
        app.MapFallback("/{**path}", () => Error("API route not found.", 404));
        return app;

        IResult Read<T>(Func<PriceQueries, T?> query) where T : class
        {
            using var db = OpenDatabase();
            var result = query(new PriceQueries(db));
            return result is null ? Error("Item not found.", 404) : Results.Json(result);
        }

        SqliteStore OpenDatabase()
        {
            if (!File.Exists(database))
                throw new FileNotFoundException($"SQLite database not found: {database}. See README.md.", database);
            return new(database);
        }
    }

    private static bool SchedulerAvailable() =>
        OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("PRICEWATCH_SCHEDULER_ENABLED") != "0";

    private static ScheduleCommand ReadScheduleCommand(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("Invalid payload.");
        var operation = Property(body, "operation");
        if (operation is not ("save" or "run" or "stop" or "enable" or "disable" or "remove"))
            throw new ArgumentException("Unknown scheduler operation.");
        if (body.EnumerateObject().Any(value => value.Name is not ("operation" or "at" or "frequency" or "days")))
            throw new ArgumentException("Unsupported scheduler setting.");
        if (operation != "save")
        {
            if (body.EnumerateObject().Any(value => value.Name != "operation"))
                throw new ArgumentException("Unexpected operation parameters.");
            return new(operation);
        }

        var at = Property(body, "at");
        var frequency = Property(body, "frequency");
        if (at is null || frequency is not ("daily" or "weekly"))
            throw new ArgumentException("Select a valid time and recurrence.");
        if (!body.TryGetProperty("days", out var rawDays) || rawDays.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("Choose valid weekdays.");
        var days = rawDays.EnumerateArray().ToArray();
        if (days.Length > 7 || (days.Length == 0 && frequency == "weekly")
            || days.Any(day => day.ValueKind != JsonValueKind.String || !ScheduleCommand.Weekdays.Contains(day.GetString())))
            throw new ArgumentException("Choose valid weekdays.");
        return ScheduleCommand.Parse(["save", at, frequency, days.Length == 0
            ? "Monday" : string.Join(',', days.Select(day => day.GetString()))]);
    }

    private static string? Property(JsonElement body, string key) =>
        body.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static string? Parameter(HttpRequest request, string name) => request.Query[name].FirstOrDefault();
    private static string? MediaType(HttpRequest request) => request.ContentType?.Split(';', 2)[0].Trim().ToLowerInvariant();
    private static IResult Error(string error, int statusCode) => Results.Json(new { error }, statusCode: statusCode);
}
