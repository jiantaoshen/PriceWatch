using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace PriceWatch.PlaywrightWorker;

internal sealed record ScrapeJob(string ItemId, long SourceId, string Name, string Store, string Url);

internal sealed record ScrapeResult(
    string ItemId, long SourceId, bool Ok, double? Price, string? Method, string? Error, string ObservedAt)
{
    public static ScrapeResult Success(ScrapeJob job, double price, string? method) =>
        new(job.ItemId, job.SourceId, true, price, method, null, Timestamp());

    public static ScrapeResult Failed(ScrapeJob job, string error) =>
        new(job.ItemId, job.SourceId, false, null, null, error, Timestamp());

    internal static ScrapeResult Failed(ScrapeJob job, Exception error, bool navigationBlocked) =>
        Failed(job, navigationBlocked || error is UnsafeNetworkTargetException
            ? "Unsafe navigation blocked"
            : error is TimeoutException ? "Product page timed out." : "Could not read the product page.");

    // Keep the UTC format used by the existing SQLite timestamps and alert queries.
    private static string Timestamp() =>
        DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffffzzz", CultureInfo.InvariantCulture);
}

internal static class BrowserScraper
{
    public static async Task<IReadOnlyList<ScrapeResult>> RunAsync(ScrapeJob[] jobs, bool headless)
    {
        if (jobs.Length == 0)
            return [];

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Firefox.LaunchAsync(new()
        {
            Headless = headless,
            FirefoxUserPrefs = new Dictionary<string, object>
            {
                ["media.peerconnection.enabled"] = false,
                ["network.dns.disablePrefetch"] = true,
                ["network.prefetch-next"] = false,
                ["network.http.speculative-parallel-limit"] = 0,
            },
        });

        var results = new List<ScrapeResult>(jobs.Length);
        foreach (var job in jobs)
        {
            Console.Error.WriteLine($"Scraping source {job.SourceId}");
            results.Add(await ScrapeAsync(browser, job));
        }
        return results;
    }

    private static async Task<ScrapeResult> ScrapeAsync(IBrowser browser, ScrapeJob job)
    {
        GuardedRoutes? routes = null;
        try
        {
            var guard = new PublicNetworkGuard();
            var target = await guard.ValidateAsync(job.Url, useCache: false);
            await using var context = await browser.NewContextAsync(new()
            {
                Locale = "sv-SE",
                ViewportSize = new() { Width = 1440, Height = 1100 },
                ServiceWorkers = ServiceWorkerPolicy.Block,
                AcceptDownloads = false,
            });

            routes = new GuardedRoutes(guard, context.APIRequest);
            await context.RouteWebSocketAsync(new Regex("^wss?://", RegexOptions.IgnoreCase), CloseSocket);
            await context.RouteAsync("**/*", routes.HandleAsync);
            var page = await context.NewPageAsync();
            page.Popup += ClosePopup;
            var response = await page.GotoAsync(job.Url, new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 60000 });
            await guard.ValidateAsync(page.Url, useCache: false);

            // A 403 document is a challenge, not a product page. Only independent fallbacks can help.
            var productPage = response?.Status == 403 ? null : page;
            for (var attempt = 0; attempt < 4 && !routes.NavigationBlocked; attempt++)
            {
                var (price, method) = await PriceExtractor.ExtractAsync(productPage, job.Name, target,
                    attempt == 0 ? routes.GetMarkdownAsync : null);
                if (price is double value && !routes.NavigationBlocked)
                    return ScrapeResult.Success(job, value, method);
                if (productPage is null)
                    break;
                if (attempt < 3)
                    await Task.Delay(1000);
            }
            return ScrapeResult.Failed(job, routes.NavigationBlocked
                ? "Unsafe navigation blocked"
                : "Could not extract product price");
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Source {job.SourceId} failed: {error}");
            return ScrapeResult.Failed(job, error, routes?.NavigationBlocked == true);
        }
    }

    private static async void ClosePopup(object? sender, IPage popup)
    {
        try
        {
            await popup.CloseAsync();
        }
        catch (PlaywrightException)
        {
            if (!popup.IsClosed)
                Console.Error.WriteLine("Playwright could not close a popup.");
        }
    }

    private static async void CloseSocket(IWebSocketRoute socket)
    {
        try
        {
            await socket.CloseAsync(new() { Code = 1008, Reason = "PriceWatch blocks WebSockets" });
        }
        catch (PlaywrightException)
        {
            // The socket never connects to the server unless ConnectToServer is called.
            Console.Error.WriteLine("Playwright could not close a blocked WebSocket.");
        }
    }
}
