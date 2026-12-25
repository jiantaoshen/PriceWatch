namespace AiAvatar.Backend.Infrastructure;

internal static class ApiErrors
{
    public static void AddApiErrors(this IServiceCollection services)
    {
        // Avoid exposing parser diagnostics in framework-generated validation responses.
        services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
            context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier);
        services.AddExceptionHandler<ApiExceptionHandler>();
    }

    public static void UseApiErrors(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages(context =>
        {
            var status = context.HttpContext.Response.StatusCode;
            return Results.Problem(statusCode: status, detail: RequestMessage(status)).ExecuteAsync(context.HttpContext);
        });
    }

    internal static string RequestMessage(int status) => status switch
    {
        StatusCodes.Status404NotFound => "API route not found.",
        StatusCodes.Status405MethodNotAllowed => "Method not allowed.",
        StatusCodes.Status413PayloadTooLarge => "Request too large.",
        StatusCodes.Status415UnsupportedMediaType => "Expected JSON request.",
        _ => "Invalid HTTP request.",
    };
}
