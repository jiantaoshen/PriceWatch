namespace PriceWatch.Scheduler.Tests;

public class PriceStoreTests
{
    [Fact]
    public void SummaryTracksDistinctPriceChangesAndTheLifetimeLow()
    {
        using var fixture = new TestDatabase();
        var queries = new PriceQueries(fixture.Db);
        Check(null, null, null);
        fixture.Save(120);
        Check("120.0000", null, "120.0000");
        fixture.RegisterRun("drop");
        fixture.Save(100, "drop");
        Check("100.0000", "120.0000", "100.0000");
        fixture.RegisterRun("repeat");
        fixture.Save(100, "repeat");
        Check("100.0000", "120.0000", "100.0000");
        Assert.Equal(2, queries.Item("item1")!.BestHistory.Count);
        fixture.RegisterRun("rise");
        fixture.Save(110, "rise");
        Check("110.0000", "100.0000", "100.0000");
        fixture.RegisterRun("failure");
        fixture.Save(null, "failure", error: "timeout");
        Check("110.0000", "100.0000", "100.0000");
        fixture.RegisterRun("new-low");
        fixture.Save(90.1234, "new-low");
        Check("90.1234", "110.0000", "90.1234");

        void Check(string? current, string? previous, string? lowest)
        {
            var item = queries.Item("item1")!.Item;
            Assert.Equal(current, item["current_price"]);
            Assert.Equal(previous, item["previous_price"]);
            Assert.Equal(lowest, item["lowest_price"]);
        }
    }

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
