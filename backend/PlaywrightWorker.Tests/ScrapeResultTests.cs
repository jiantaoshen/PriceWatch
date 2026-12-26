namespace PriceWatch.PlaywrightWorker.Tests;

public class ScrapeResultTests
{
    [Fact]
    public void BrowserExceptionsYieldOnlyPublicMessages()
    {
        var job = new ScrapeJob("item", 1, "Item", "Shop", "https://example.com");
        var error = new InvalidOperationException("private diagnostic");
        Assert.Equal("Could not read the product page.", ScrapeResult.Failed(job, error, false).Error);
        Assert.Equal("Unsafe navigation blocked", ScrapeResult.Failed(job, error, true).Error);
        Assert.Equal("Unsafe navigation blocked", ScrapeResult.Failed(job, new UnsafeNetworkTargetException(error.Message), false).Error);
        Assert.Equal("Product page timed out.", ScrapeResult.Failed(job, new TimeoutException(error.Message), false).Error);
    }
}
