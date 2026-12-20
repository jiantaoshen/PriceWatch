using System.Net;

namespace PriceWatch.PlaywrightWorker.Tests;

public class PublicNetworkGuardTests
{
    [Theory]
    [InlineData("file:///etc/passwd")]
    [InlineData("ftp://example.com/file")]
    [InlineData("http://localhost/")]
    [InlineData("http://localhost./")]
    [InlineData("http://router/")]
    [InlineData("http://printer.local/")]
    [InlineData("http://gateway.home.arpa/")]
    [InlineData("http://user:pass@example.com/")]
    [InlineData("https://example.com:8443/")]
    [InlineData("http://127.0.0.1/")]
    [InlineData("http://10.0.0.1/")]
    [InlineData("http://172.16.0.1/")]
    [InlineData("http://192.168.1.1/")]
    [InlineData("http://169.254.169.254/")]
    [InlineData("http://100.64.0.1/")]
    [InlineData("http://[::1]/")]
    [InlineData("http://[fc00::1]/")]
    [InlineData("http://[fe80::1]/")]
    [InlineData("http://[::ffff:127.0.0.1]/")]
    [InlineData("https://example.com\n@127.0.0.1/")]
    [InlineData("https://example.com\\@127.0.0.1/")]
    [InlineData("https://example.com\u0000/")]
    public void RejectsDisallowedTargetsBeforeDns(string url) =>
        Assert.Throws<UnsafeNetworkTargetException>(() => PublicNetworkGuard.ParseTarget(url));

    [Theory]
    [InlineData("https://example.com/product", 443)]
    [InlineData("http://example.com:80/product", 80)]
    [InlineData("https://8.8.8.8/", 443)]
    [InlineData("https://[2606:4700:4700::1111]/", 443)]
    public void AcceptsPublicTargets(string url, int port) =>
        Assert.Equal(port, PublicNetworkGuard.ParseTarget(url).Port);

    [Fact]
    public async Task RejectsDnsWithAnyNonPublicAnswer()
    {
        var guard = new PublicNetworkGuard(_ => Task.FromResult<IPAddress[]>(
            [IPAddress.Parse("93.184.216.34"), IPAddress.Parse("192.168.1.20")]));

        await Assert.ThrowsAsync<UnsafeNetworkTargetException>(() => guard.ValidateAsync("https://example.com/"));
    }

    [Fact]
    public async Task CachesPublicAnswersAndRevalidatesNavigation()
    {
        var calls = 0;
        var guard = new PublicNetworkGuard(_ => Task.FromResult<IPAddress[]>(
            [IPAddress.Parse(++calls == 1 ? "93.184.216.34" : "127.0.0.1")]));
        const string url = "https://example.com/";

        await guard.ValidateAsync(url);
        await guard.ValidateAsync(url);
        Assert.Equal(1, calls);
        await Assert.ThrowsAsync<UnsafeNetworkTargetException>(() => guard.ValidateAsync(url, useCache: false));
        Assert.Equal(2, calls);
    }
}
