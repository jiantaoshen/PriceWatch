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
    private const string ChatSearchRoute = "/internal/chat/products";
    private const string ChatAccessHeader = "X-PriceWatch-Chat";

    public static WebApplication Build(string root, ScheduleManager scheduler, int port = Port, string? databasePath = null,
        string? chatKey = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = root });
        builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
            context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier);
        builder.Services.AddExceptionHandler<ApiExceptionHandler>();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(IPAddress.Loopback, port);
            options.Limits.MaxRequestBodySize = FormLimit;
        });
        var app = builder.Build();
        var database = ScrapeLauncher.GetDatabasePath(root, databasePath ?? Environment.GetEnvironmentVariable("PRICEWATCH_SQLITE_PATH"));
        PriceDatabase.EnsureCreated(database);
        chatKey ??= Environment.GetEnvironmentVariable("PRICEWATCH_CHAT_KEY");
        var scheduleWrites = new SemaphoreSlim(1);

        app.UseExceptionHandler();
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
            if (post && (request.Path == ChatSearchRoute || request.Headers.ContainsKey(ChatAccessHeader)))
            {
                var chatPath = request.Path == ChatSearchRoute || request.Path == "/api/mutations/save-item"
                    || request.Path == "/api/mutations/delete-item";
                if (!chatPath || string.IsNullOrEmpty(chatKey) || request.Headers.ContainsKey("Origin")
                    || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(chatKey),
                        Encoding.UTF8.GetBytes(request.Headers[ChatAccessHeader].ToString())))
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
            }
            if (post)
            {
                var limit = request.Path.Equals("/api/scheduler", StringComparison.OrdinalIgnoreCase) ? ScheduleLimit : FormLimit;
                if (request.ContentLength > limit)
                {
                    await Error("Request too large.", 413).ExecuteAsync(context);
                    return;
                }
                if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
                    size.MaxRequestBodySize = limit;
            }

            await next(context);
        });

        app.MapGet("/api/capabilities", () => Results.Json(new { scheduler = SchedulerAvailable() }));
        app.MapGet("/api/products", (HttpRequest request) =>
            Read(request, query => query.Products(request.Query["filter"], Parameter(request, "q"),
                Parameter(request, "sort"), Parameter(request, "page"))));
        app.MapGet("/api/items/{id}", (HttpRequest request, string id) => Read(request, query => query.Item(id)));
        app.MapGet("/api/runs", (HttpRequest request) =>
            Read(request, query => query.Runs(Parameter(request, "id"), Parameter(request, "page"), Parameter(request, "resultsPage"))));
        app.MapGet("/api/notifications", (HttpRequest request) => Read(request, query => query.Alerts(Parameter(request, "page"))));
        app.MapPost(ChatSearchRoute, async (HttpRequest request) =>
        {
            // Require the exact path checked above, including when routing accepts a trailing slash.
            if (request.Path != ChatSearchRoute) return Error("Chat access denied.", 403);
            if (MediaType(request) != "application/x-www-form-urlencoded") return Error("Expected form data.", 415);
            var form = await ReadFormAsync(request);
            if (form is null) return Error("Invalid form data.", 400);
            var query = form["q"].ToString().Trim();
            var intent = form["intent"].ToString();
            if (query.Length is 0 or > 200 || intent is not ("search" or "change" or "delete"))
                return Error("Invalid product search.", 400);
            using var db = OpenDatabase(request, readOnly: true);
            var archivedOnly = intent != "change" && form["archived_only"] == "1";
            return Results.Json(new PriceQueries(db).ChatProducts(query, intent != "change", form["page"], archivedOnly));
        });
        app.MapPost("/api/mutations/{operation}", async (HttpRequest request, string operation) =>
        {
            if (MediaType(request) != "application/x-www-form-urlencoded")
                return Error("Expected form data.", 415);
            var form = await ReadFormAsync(request);
            if (form is null) return Error("Invalid form data.", 400);
            using var db = OpenDatabase(request);
            return MutationResponse(new PriceMutations(db).Apply(operation, form, fromChat: request.Headers.ContainsKey(ChatAccessHeader)),
                static saved => Results.Json(new { redirect = saved.Redirect }));
        });
        app.MapGet("/api/scheduler", async (CancellationToken cancellationToken) =>
        {
            if (!SchedulerAvailable()) return Error("Windows Task Scheduler is unavailable.", 501);
            return ScheduleResponse(await scheduler.ExecuteAsync(new ScheduleCommand("status"), cancellationToken));
        });
        app.MapPost("/api/scheduler", async (HttpRequest request) =>
        {
            if (!SchedulerAvailable()) return Error("Windows Task Scheduler is unavailable.", 501);
            if (MediaType(request) != "application/json") return Error("Expected JSON request.", 415);
            var cancellationToken = request.HttpContext.RequestAborted;
            var command = await ReadScheduleCommandAsync(request.Body, cancellationToken);
            if (command is InvalidSchedule invalid) return ScheduleResponse(invalid);

            await scheduleWrites.WaitAsync(cancellationToken);
            try { return ScheduleResponse(await scheduler.ExecuteAsync(command, cancellationToken)); }
            finally { scheduleWrites.Release(); }
        });
        app.MapPost("/api/notifications/test", async () =>
        {
            try
            {
                await WindowsNotification.SendAsync(WindowsNotification.TestItems);
                return Results.Json(new { redirect = "/notifications?message=sent" });
            }
            catch (Exception error) when (error is InvalidOperationException or System.Runtime.InteropServices.ExternalException)
            {
                app.Logger.LogError(error, "Windows notification test failed");
                return Error(PriceAlerts.DeliveryError, StatusCodes.Status503ServiceUnavailable);
            }
        });
        app.MapFallback("/{**path}", () => Error("API route not found.", 404));
        return app;

        IResult Read<T>(HttpRequest request, Func<PriceQueries, T?> query) where T : class
        {
            using var db = OpenDatabase(request, readOnly: true);
            var result = query(new PriceQueries(db));
            return result is null ? Error("Item not found.", 404) : Results.Json(result);
        }

        SqliteStore OpenDatabase(HttpRequest request, bool readOnly = false)
        {
            if (!File.Exists(database))
                throw new FileNotFoundException($"SQLite database not found: {database}. See README.md.", database);
            return new(database, request.HttpContext.RequestAborted, readOnly);
        }
    }

    private static IResult MutationResponse(MutationResult result, Func<MutationSucceeded, IResult> success) => result switch
    {
        MutationSucceeded saved => success(saved),
        InvalidMutation invalid => Error(invalid.Message, StatusCodes.Status400BadRequest),
        MutationNotFound missing => Error(missing.Message, StatusCodes.Status404NotFound),
        MutationConflict conflict => Error(conflict.Message, StatusCodes.Status409Conflict),
    };

    private static async Task<IFormCollection?> ReadFormAsync(HttpRequest request)
    {
        try { return await request.ReadFormAsync(request.HttpContext.RequestAborted); }
        catch (InvalidDataException) { return null; }
    }

    private static bool SchedulerAvailable() =>
        OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("PRICEWATCH_SCHEDULER_ENABLED") != "0";

    internal static IResult ScheduleResponse(ScheduleResult result) => result switch
    {
        TaskStatus status => Results.Json(status),
        InvalidSchedule invalid => Results.Problem(detail: invalid.Message, statusCode: StatusCodes.Status400BadRequest),
        TaskNotInstalled missing => Results.Problem(detail: missing.Message, statusCode: StatusCodes.Status404NotFound),
        UnmanagedTask unmanaged => Results.Problem(detail: unmanaged.Message, statusCode: StatusCodes.Status409Conflict),
        ScheduleChanged changed => Results.Problem(detail: changed.Message, statusCode: StatusCodes.Status409Conflict),
    };

    internal static async Task<ScheduleCommandResult> ReadScheduleCommandAsync(Stream stream, CancellationToken cancellationToken)
    {
        try
        {
            using var body = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return ReadScheduleCommand(body.RootElement);
        }
        catch (JsonException)
        {
            return new InvalidSchedule("Invalid JSON body.");
        }
    }

    private static ScheduleCommandResult ReadScheduleCommand(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object)
            return new InvalidSchedule("Invalid payload.");
        var operation = Property(body, "operation");
        if (operation is not ("save" or "run" or "stop" or "enable" or "disable" or "remove"))
            return new InvalidSchedule("Unknown scheduler operation.");
        if (body.EnumerateObject().Any(value => value.Name is not ("operation" or "at" or "frequency" or "days")))
            return new InvalidSchedule("Unsupported scheduler setting.");
        if (operation != "save")
        {
            if (body.EnumerateObject().Any(value => value.Name != "operation"))
                return new InvalidSchedule("Unexpected operation parameters.");
            return new ScheduleCommand(operation);
        }

        if (!body.TryGetProperty("days", out var days) || days.ValueKind != JsonValueKind.Array
            || days.EnumerateArray().Any(day => day.ValueKind != JsonValueKind.String))
            return new InvalidSchedule("Choose valid weekdays.");
        return ScheduleCommand.Save(Property(body, "at"), Property(body, "frequency"),
            days.EnumerateArray().Select(day => day.GetString()!).ToArray());
    }

    private static string? Property(JsonElement body, string key) =>
        body.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static string? Parameter(HttpRequest request, string name) => request.Query[name].FirstOrDefault();
    private static string? MediaType(HttpRequest request) => request.ContentType?.Split(';', 2)[0].Trim().ToLowerInvariant();
    internal static IResult Error(string message, int statusCode) => Results.Problem(detail: message, statusCode: statusCode);
}
