using System.Globalization;
using System.Text;
using Microsoft.Playwright;

namespace PriceWatch.PlaywrightWorker;

internal sealed class GuardedRoutes(PublicNetworkGuard guard, IAPIRequestContext api)
{
    private const int MaxRedirects = 8;
    private const int MaxRequests = 160;
    private const int MaxResponseBytes = 12 * 1024 * 1024;
    private static readonly string[] OriginHeaders = ["cookie", "authorization", "proxy-authorization", "host"];
    private static readonly string[] EntityHeaders = ["content-type", "content-length"];
    private static readonly HashSet<string> ExcludedResponseHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "content-length", "content-encoding", "transfer-encoding", "location", "set-cookie",
    };

    private int requestCount;
    private volatile bool navigationBlocked;

    public bool NavigationBlocked => navigationBlocked;

    internal async Task<string?> GetMarkdownAsync(string url)
    {
        Charge();
        var target = await guard.ValidateAsync(url, useCache: false);
        var response = await api.FetchAsync(target.AbsoluteUri, new()
        {
            Headers = new Dictionary<string, string> { ["Accept"] = "text/markdown", ["User-Agent"] = "PriceWatch/1.0" },
            MaxRedirects = 0,
            Timeout = 10000,
        });
        try
        {
            if (response.Status != 200 || !response.Headers.TryGetValue("content-type", out var type)
                || !type.Split(';', 2)[0].Trim().Equals("text/markdown", StringComparison.OrdinalIgnoreCase))
                return null;

            return Encoding.UTF8.GetString(await ReadBodyAsync(response));
        }
        finally
        {
            await response.DisposeAsync();
        }
    }

    internal async Task HandleAsync(IRoute route)
    {
        try
        {
            await FetchAsync(route);
        }
        catch (Exception error)
        {
            if (route.Request.IsNavigationRequest)
                navigationBlocked = true;
            var unsafeTarget = error is UnsafeNetworkTargetException;
            Console.Error.WriteLine(unsafeTarget
                ? $"Blocked unsafe browser request: {error.Message}"
                : $"Browser request failed: {error.GetType().Name}");
            try
            {
                await route.AbortAsync(unsafeTarget ? "blockedbyclient" : "failed");
            }
            catch (PlaywrightException)
            {
                // Navigation can end before the abort completes. Never retry the request.
                Console.Error.WriteLine("Playwright could not abort the intercepted request.");
            }
        }
    }

    private async Task FetchAsync(IRoute route)
    {
        var request = route.Request;
        Charge();
        if (request.ResourceType is "image" or "media" or "font")
        {
            await route.AbortAsync("blockedbyclient");
            return;
        }

        var url = request.Url;
        var method = request.Method;
        var headers = new Dictionary<string, string>(request.Headers, StringComparer.OrdinalIgnoreCase);
        var body = request.PostDataBuffer;

        for (var hop = 0; ; hop++)
        {
            var target = await guard.ValidateAsync(url, useCache: hop == 0 && !request.IsNavigationRequest);
            // Playwright routing sees only the first URL of a browser redirect.
            // Fetch each hop explicitly so all destinations pass the same checks.
            var response = await api.FetchAsync(target.AbsoluteUri, new()
            {
                Method = method,
                Headers = headers,
                DataByte = body,
                MaxRedirects = 0,
                Timeout = 25000,
            });
            try
            {
                if (response.Status is 301 or 302 or 303 or 307 or 308 &&
                    response.Headers.TryGetValue("location", out var location) && location.Length > 0)
                {
                    if (hop == MaxRedirects)
                        throw new UnsafeNetworkTargetException("Page exceeded the redirect limit.");
                    PublicNetworkGuard.ValidateCharacters(location);
                    if (!Uri.TryCreate(target, location, out var next))
                        throw new UnsafeNetworkTargetException("Redirect target is invalid.");

                    if (next.Scheme != target.Scheme || next.IdnHost != target.IdnHost || next.Port != target.Port)
                        foreach (var header in OriginHeaders)
                            headers.Remove(header);
                    if (response.Status == 303 || (response.Status is 301 or 302 &&
                                                   method.Equals("POST", StringComparison.OrdinalIgnoreCase)))
                    {
                        method = "GET";
                        body = null;
                        foreach (var header in EntityHeaders)
                            headers.Remove(header);
                    }
                    url = next.OriginalString;
                    Charge();
                    continue;
                }

                // Fulfill with validated bytes and prevent a browser-initiated redirect.
                await route.FulfillAsync(new()
                {
                    Status = response.Status,
                    Headers = response.Headers.Where(header => !ExcludedResponseHeaders.Contains(header.Key)).ToDictionary(),
                    BodyBytes = await ReadBodyAsync(response),
                });
                return;
            }
            finally
            {
                await response.DisposeAsync();
            }
        }
    }

    private static async Task<byte[]> ReadBodyAsync(IAPIResponse response)
    {
        if (response.Headers.TryGetValue("content-length", out var declaredSize) &&
            long.TryParse(declaredSize, CultureInfo.InvariantCulture, out var size) && size > MaxResponseBytes)
            throw new UnsafeNetworkTargetException("Page resource exceeds size limit.");
        var content = await response.BodyAsync();
        if (content.Length > MaxResponseBytes)
            throw new UnsafeNetworkTargetException("Page resource exceeds size limit.");
        return content;
    }

    private void Charge()
    {
        if (Interlocked.Increment(ref requestCount) > MaxRequests)
            throw new UnsafeNetworkTargetException("Page exceeded the permitted request budget.");
    }
}
