using Microsoft.AspNetCore.Diagnostics;

namespace PriceWatch.Scheduler;

internal sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (context.RequestAborted.IsCancellationRequested && exception is OperationCanceledException or IOException)
        {
            context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            return true;
        }

        // The exception middleware clears the original response headers.
        context.Response.Headers.XContentTypeOptions = "nosniff";
        if (exception is BadHttpRequestException badRequest)
        {
            var message = badRequest.StatusCode == StatusCodes.Status413PayloadTooLarge
                ? "Request too large." : "Invalid HTTP request.";
            await LocalApi.Error(message, badRequest.StatusCode).ExecuteAsync(context);
            return true;
        }

        logger.LogError(exception, "PriceWatch API request failed for {Method} {Path}. TraceId: {TraceId}",
            context.Request.Method, context.Request.Path, context.TraceIdentifier);
        await LocalApi.Error("An unexpected server error occurred.", StatusCodes.Status500InternalServerError)
            .ExecuteAsync(context);
        return true;
    }
}
