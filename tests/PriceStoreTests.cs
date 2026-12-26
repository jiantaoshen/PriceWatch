namespace PriceWatch.Scheduler.Tests;

public class PriceStoreTests
{
    [Fact]
    public void WorkerAndHistoricalDiagnosticsStayOutOfPublicResults()
    {
        using var fixture = new TestDatabase();
        const string diagnostic = "internal browser exception with private path";
        const string safe = "Product check failed. See the scrape log for details.";
        Assert.Equal("Failed", fixture.Save(null, error: diagnostic));
        Assert.Equal(safe, fixture.Db.Scalar("SELECT error FROM scrape_results"));
        var queries = new PriceQueries(fixture.Db);
        fixture.Db.Execute("UPDATE scrape_results SET error=$error", ("$error", diagnostic));
        Assert.Equal(safe, Assert.Single(queries.Runs("run1", null, null).Results!.Items)["error"]);
        fixture.Db.Execute("UPDATE scrape_results SET error=$error", ("$error", ScrapeErrors.Exited(2)));
        Assert.Equal("Playwright worker exited with code 2.", Assert.Single(queries.Runs("run1", null, null).Results!.Items)["error"]);
    }

    [Fact]
    public void SavesExactPriceAndBestOffer()
    {
        using var fixture = new TestDatabase();
        Assert.Equal("Success", fixture.Save(99.50));
        Assert.Equal(1L, fixture.Db.Scalar("SELECT COUNT(*) FROM price_history"));
        Assert.Equal("99.5000", fixture.Db.Scalar("SELECT current_price FROM tracked_items"));
        Assert.Equal(1L, fixture.Db.Scalar("SELECT COUNT(*) FROM best_price_states"));
        Assert.Null(fixture.Db.Scalar("PRAGMA foreign_key_check"));
    }

    [Theory]
    [InlineData(null, "timeout")]
    [InlineData(null, null)]
    [InlineData(double.NaN, null)]
    [InlineData(0d, null)]
    [InlineData(-1d, null)]
    [InlineData(1e11, null)]
    public void InvalidQuoteIsRecordedWithoutPriceHistory(double? price, string? error)
    {
        using var fixture = new TestDatabase();
        Assert.Equal("Failed", fixture.Save(price, error: error));
        Assert.Equal(0L, fixture.Db.Scalar("SELECT COUNT(*) FROM price_history"));
        Assert.Equal("Failed", fixture.Db.Scalar("SELECT result_status FROM scrape_results"));
        Assert.NotNull(fixture.Db.Scalar("SELECT error FROM scrape_results"));
    }

    [Theory]
    [InlineData(10, "10.0000")]
    [InlineData(200, "200.0000")]
    public void LargePriceChangesAreSuccessful(double price, string expected)
    {
        using var fixture = new TestDatabase();
        fixture.SetBaseline();
        Assert.Equal("Success", fixture.Save(price));
        Assert.Equal("Success", fixture.Db.Scalar("SELECT result_status FROM scrape_results"));
        Assert.Null(fixture.Db.Scalar("SELECT error FROM scrape_results"));
        Assert.Equal(expected, fixture.Db.Scalar("SELECT current_price FROM tracked_items"));
        Assert.Equal(expected, fixture.Db.Scalar("SELECT price FROM best_price_states"));
        Assert.Equal(expected, fixture.Db.Scalar("SELECT price FROM price_history WHERE scrape_result_id IS NOT NULL"));
    }

    [Fact]
    public void FailedExtractionPreservesTheLastSuccessfulPrice()
    {
        using var fixture = new TestDatabase();
        fixture.Save(99);
        fixture.RegisterRun("run2");
        const string reason = "Could not extract product price";
        Assert.Equal("Failed", fixture.Save(null, "run2", error: reason));
        var result = Assert.Single(new PriceQueries(fixture.Db).Runs("run2", null, null).Results!.Items);
        Assert.Equal("Failed", result["result_status"]);
        Assert.Equal(reason, result["error"]);
        Assert.Equal("99.0000", fixture.Db.Scalar("SELECT current_price FROM tracked_items"));
        Assert.Single(fixture.Db.Rows("SELECT id FROM price_history"));
    }
}
