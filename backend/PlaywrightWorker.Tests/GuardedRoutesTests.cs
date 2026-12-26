using System.Net;
using System.Reflection;
using Microsoft.Playwright;

namespace PriceWatch.PlaywrightWorker.Tests;

public class GuardedRoutesTests
{
    [Theory]
    [InlineData(200, "text/markdown; charset=utf-8", "ok")]
    [InlineData(200, "text/html", null)]
    [InlineData(403, "text/markdown", null)]
    [InlineData(302, "text/markdown", null)]
    public async Task MarkdownRequiresSuccessAndNeverFollowsRedirects(int status, string type, string? expected)
    {
        var fixture = new RouteFixture();
        fixture.Enqueue(status, new() { ["content-type"] = type, ["location"] = "https://other.example/" });

        Assert.Equal(expected, await fixture.Routes.GetMarkdownAsync("https://www.apotea.se/drops.md"));
        Assert.Equal(["www.apotea.se"], fixture.DnsLookups);
        var request = Assert.Single(fixture.Fetches);
        Assert.Equal(0, request.MaxRedirects);
        Assert.Equal("text/markdown", request.Headers["Accept"]);
        Assert.Equal(1, fixture.Disposed);
    }

    [Fact]
    public async Task MarkdownRejectsPrivateTargetsBeforeFetching()
    {
        var fixture = new RouteFixture();
        await Assert.ThrowsAsync<UnsafeNetworkTargetException>(() =>
            fixture.Routes.GetMarkdownAsync("http://127.0.0.1/product.md"));
        Assert.Empty(fixture.Fetches);
    }

    [Theory]
    [InlineData("http://127.0.0.1/admin")]
    [InlineData("http://192.168.1.1/")]
    [InlineData("file:///etc/passwd")]
    [InlineData("https://user:password@example.net/")]
    [InlineData("http://169.254.169.254/")]
    [InlineData("https://example.net:9000/admin")]
    [InlineData("http://[::1]/")]
    public async Task BlocksUnsafeRedirectBeforeFetching(string location)
    {
        var fixture = new RouteFixture();
        fixture.Enqueue(302, new() { ["location"] = location });

        await fixture.HandleAsync();

        Assert.Single(fixture.Fetches);
        Assert.Equal("blockedbyclient", fixture.Aborted);
        Assert.Null(fixture.Fulfilled);
        Assert.Equal(1, fixture.Disposed);
    }

    [Fact]
    public async Task NavigationStaysBlockedWhenTheRouteClosesBeforeAbort()
    {
        var fixture = new RouteFixture();
        fixture.Enqueue(302, new() { ["location"] = "http://127.0.0.1/" });

        await fixture.HandleAsync(routeClosed: true);

        Assert.True(fixture.Routes.NavigationBlocked);
        Assert.Single(fixture.Fetches);
        Assert.Equal("blockedbyclient", fixture.Aborted);
        Assert.Null(fixture.Fulfilled);
        Assert.Equal(1, fixture.Disposed);
    }

    [Fact]
    public async Task PublicRedirectDropsOriginCredentialsAndDisablesAutomaticRedirects()
    {
        var fixture = new RouteFixture();
        fixture.Enqueue(302, new() { ["location"] = "https://other.example/page" });
        fixture.Enqueue(200, new() { ["set-cookie"] = "session=foo", ["content-type"] = "text/html" });

        await fixture.HandleAsync();

        Assert.Equal(["shop.example", "other.example"], fixture.DnsLookups);
        Assert.Collection(fixture.Fetches,
            first => Assert.Equal("Bearer secret", first.Headers["authorization"]),
            second =>
            {
                Assert.Equal("https://other.example/page", second.Url);
                Assert.DoesNotContain("authorization", second.Headers);
                Assert.DoesNotContain("cookie", second.Headers);
            });
        Assert.All(fixture.Fetches, fetch => Assert.Equal(0, fetch.MaxRedirects));
        Assert.Equal("ok"u8.ToArray(), fixture.Fulfilled!.BodyBytes);
        Assert.DoesNotContain(fixture.Fulfilled.Headers!, header => header.Key == "set-cookie");
        Assert.Equal(2, fixture.Disposed);
    }

    [Fact]
    public async Task StopsAfterEightRedirectHops()
    {
        var fixture = new RouteFixture();
        for (var hop = 0; hop < 9; hop++)
            fixture.Enqueue(302, new() { ["location"] = "/loop" });

        await fixture.HandleAsync();

        Assert.Equal(9, fixture.Fetches.Count);
        Assert.Equal("blockedbyclient", fixture.Aborted);
        Assert.Null(fixture.Fulfilled);
    }

    [Fact]
    public async Task BlocksOversizedResourcesAndDisposesTheResponse()
    {
        var fixture = new RouteFixture();
        fixture.Enqueue(200, new() { ["content-length"] = "31457280" });

        await fixture.HandleAsync();

        Assert.Equal("blockedbyclient", fixture.Aborted);
        Assert.Null(fixture.Fulfilled);
        Assert.Equal(1, fixture.Disposed);
    }

    [Fact]
    public async Task BlocksImagesWithoutFetchingAndChargesThemToTheRequestBudget()
    {
        var fixture = new RouteFixture();
        for (var request = 0; request < 160; request++)
            await fixture.HandleAsync("image");
        Assert.Equal("blockedbyclient", fixture.Aborted);
        Assert.False(fixture.Routes.NavigationBlocked);

        await fixture.HandleAsync();

        Assert.Empty(fixture.Fetches);
        Assert.True(fixture.Routes.NavigationBlocked);
    }

    private sealed class RouteFixture
    {
        private readonly Queue<IAPIResponse> responses = new();
        public readonly List<(string Url, int? MaxRedirects, Dictionary<string, string> Headers)> Fetches = [];
        public readonly List<string> DnsLookups = [];
        public GuardedRoutes Routes { get; }
        public RouteFulfillOptions? Fulfilled { get; private set; }
        public string? Aborted { get; private set; }
        public int Disposed { get; private set; }

        public RouteFixture()
        {
            var guard = new PublicNetworkGuard(host =>
            {
                DnsLookups.Add(host);
                return Task.FromResult<IPAddress[]>([IPAddress.Parse("93.184.216.34")]);
            });
            var api = TestDouble.Create<IAPIRequestContext>((method, args) =>
            {
                Assert.Equal(nameof(IAPIRequestContext.FetchAsync), method);
                var options = (APIRequestContextOptions)args[1]!;
                Fetches.Add(((string)args[0]!, options.MaxRedirects, new(options.Headers!)));
                return Task.FromResult(responses.Dequeue());
            });
            Routes = new GuardedRoutes(guard, api);
        }

        public void Enqueue(int status, Dictionary<string, string> headers) =>
            responses.Enqueue(TestDouble.Create<IAPIResponse>((method, _) => method switch
            {
                "get_Status" => status,
                "get_Headers" => headers,
                nameof(IAPIResponse.BodyAsync) => Task.FromResult("ok"u8.ToArray()),
                nameof(IAPIResponse.DisposeAsync) => DisposeResponse(),
                _ => throw new NotSupportedException(method),
            }));

        private ValueTask DisposeResponse()
        {
            Disposed++;
            return ValueTask.CompletedTask;
        }

        public Task HandleAsync(string resourceType = "document", bool routeClosed = false)
        {
            var request = TestDouble.Create<IRequest>((method, _) => method switch
            {
                "get_Url" => "https://shop.example/product",
                "get_Method" => "GET",
                "get_Headers" => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["authorization"] = "Bearer secret", ["cookie"] = "auth=1",
                },
                "get_PostDataBuffer" => null,
                "get_ResourceType" => resourceType,
                "get_IsNavigationRequest" => resourceType == "document",
                _ => throw new NotSupportedException(method),
            });
            var route = TestDouble.Create<IRoute>((method, args) =>
            {
                switch (method)
                {
                    case "get_Request": return request;
                    case nameof(IRoute.AbortAsync):
                        Aborted = (string)args[0]!;
                        if (routeClosed) throw new PlaywrightException("Route closed.");
                        break;
                    case nameof(IRoute.FulfillAsync): Fulfilled = (RouteFulfillOptions)args[0]!; break;
                    default: throw new NotSupportedException(method);
                }
                return Task.CompletedTask;
            });
            return Routes.HandleAsync(route);
        }
    }

    public class TestDouble : DispatchProxy
    {
        private Func<string, object?[], object?> invoke = null!;

        public static T Create<T>(Func<string, object?[], object?> invoke) where T : class
        {
            var fixture = Create<T, TestDouble>();
            ((TestDouble)(object)fixture).invoke = invoke;
            return fixture;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            invoke(targetMethod!.Name, args ?? []);
    }
}
