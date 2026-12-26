namespace PriceWatch.Scheduler;

// Old databases and older workers can contain raw browser exceptions. Only expose known messages.
internal static class ScrapeErrors
{
    public const string Missing = "Playwright worker is missing.";
    public const string Unavailable = "Could not start or communicate with the Playwright worker.";
    public const string Timeout = "Playwright worker timed out.";
    public const string InvalidJson = "Playwright worker returned invalid JSON.";
    public const string InvalidResponse = "Playwright worker returned an invalid response.";
    public const string WorkerFailure = "Playwright worker reported a failure.";
    public const string NoResult = "Worker returned no result";
    public const string NoPrice = "Scraper returned no price";
    public const string InvalidPrice = "Price must be a finite, nonnegative number";
    public const string InvalidQuantity = "Comparison quantity must be greater than zero and within the supported range.";
    public const string NonPositivePrice = "Scraped price must be greater than zero";
    public const string InvalidUnitPrice = "Unit price is outside the supported range.";
    private const string ExitPrefix = "Playwright worker exited with code ";

    public static string Exited(int code) => $"{ExitPrefix}{code}.";

    public static string? PublicMessage(string? error) => error switch
    {
        null => null,
        Missing or Unavailable or Timeout or InvalidJson or InvalidResponse or WorkerFailure or NoResult or NoPrice
            or InvalidPrice or InvalidQuantity or NonPositivePrice or InvalidUnitPrice
            or "Unsafe navigation blocked" or "Could not extract product price"
            or "Product page timed out." or "Could not read the product page." => error,
        _ when error.StartsWith(ExitPrefix, StringComparison.Ordinal) && error.EndsWith('.')
            && int.TryParse(error.AsSpan(ExitPrefix.Length..^1), out var code) => Exited(code),
        _ => "Product check failed. See the scrape log for details.",
    };
}
