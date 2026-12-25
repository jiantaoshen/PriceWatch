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

    [Fact]
    public void SuspiciousQuoteRemainsAcceptedAndRejectedQuoteDoesNotBecomeBaseline()
    {
        using var fixture = new TestDatabase();
        fixture.SetBaseline();
        Assert.Equal("Suspicious", fixture.Save(10));
        Assert.Equal("NotRequired", fixture.Db.Scalar("SELECT review_status FROM scrape_results"));
        Assert.Equal("10.000000", fixture.Db.Scalar("SELECT current_unit_price FROM tracked_items"));
        Assert.NotNull(fixture.Db.Scalar("SELECT suspicious_reason FROM scrape_results"));
        fixture.Db.Execute("UPDATE scrape_results SET review_status='Rejected',reviewed_at='now'");
        fixture.RegisterRun("run2");
        Assert.Equal("Success", fixture.Save(95, "run2", "2026-11-02T12:00:00+00:00"));
        Assert.Equal(3L, fixture.Db.Scalar("SELECT COUNT(*) FROM price_history"));
        Assert.Equal("95.000000", fixture.Db.Scalar("SELECT current_unit_price FROM tracked_items"));
        Assert.Equal("Rejected", fixture.Db.Scalar("SELECT review_status FROM scrape_results WHERE run_id='run1'"));
    }
}
