using System.Text;
using System.Text.Json;
using Microsoft.Playwright;

namespace PriceWatch.PlaywrightWorker;

internal static class Program
{
    private static readonly JsonSerializerOptions Protocol = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public static async Task<int> Main(string[] args)
    {
        Console.InputEncoding = Encoding.UTF8;
        Console.OutputEncoding = new UTF8Encoding(false);

        try
        {
            if (args is ["--install-browser"])
                return Microsoft.Playwright.Program.Main(["install", "firefox"]);

            if (args is ["--check-browser"])
            {
                using var playwright = await Playwright.CreateAsync();
                if (!File.Exists(playwright.Firefox.ExecutablePath))
                    throw new InvalidOperationException("Install Firefox by running the worker with --install-browser.");
                return 0;
            }

            var payload = JsonSerializer.Deserialize<WorkerRequest>(await Console.In.ReadToEndAsync(), Protocol)
                ?? throw new JsonException("Expected a scrape request.");
            var results = await BrowserScraper.RunAsync(payload.Jobs ?? [], payload.Headless);
            Console.WriteLine(JsonSerializer.Serialize(new { results }, Protocol));
            return 0;
        }
        catch (Exception error)
        {
            var message = ScrapeResult.ShortError(error.Message);
            Console.WriteLine(JsonSerializer.Serialize(new { error = message, results = Array.Empty<ScrapeResult>() }, Protocol));
            Console.Error.WriteLine($"fatal: {message}");
            return 1;
        }
    }

    private sealed record WorkerRequest(ScrapeJob[]? Jobs, bool Headless = true);
}
