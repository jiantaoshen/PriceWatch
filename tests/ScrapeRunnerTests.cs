namespace PriceWatch.Scheduler.Tests;

public class ScrapeRunnerTests
{
    [Fact]
    public async Task SuspiciousOnlyScanSucceedsAndDelivers()
    {
        using var fixture = new TestDatabase();
        fixture.SetBaseline();
        fixture.Db.Execute("UPDATE tracked_items SET target_unit_price='20',current_unit_price='100.000000'");
        using var output = new StringWriter();
        var delivered = 0;
        var runner = new ScrapeRunner((jobs, _) =>
        {
            Assert.Equal(fixture.Job, Assert.Single(jobs));
            return Task.FromResult<IReadOnlyList<ScrapeResult>>([new("item1", 1, true, 10, null, null)]);
        }, items =>
        {
            Assert.Equal("10.000000", Assert.Single(items).Price);
            delivered++;
            return Task.CompletedTask;
        });

        Assert.Equal(0, await runner.RunAsync(fixture.Path, output, TextWriter.Null));
        Assert.Equal(1, delivered);
        Assert.Contains("success=0, failed=0, suspicious=1", output.ToString());
        Assert.Equal("10.000000", fixture.Db.Scalar("SELECT current_unit_price FROM tracked_items"));
        Assert.Equal("100.000000", fixture.Db.Scalar("SELECT previous_unit_price FROM tracked_items"));
        Assert.Equal("Sent", fixture.Db.Scalar("SELECT status FROM price_alert_events"));
    }

    [Fact]
    public async Task PartialScanPreservesAcceptedPriceAndRecordsMissingResult()
    {
        using var fixture = new TestDatabase();
        fixture.Db.Execute("""
            INSERT INTO item_sources(id,item_id,store,url,scraping_enabled,default_quantity,created_at,updated_at)
            VALUES (2,'item1','Shop Two','https://shop.example',1,'1','now','now')
            """);
        var runner = new ScrapeRunner((_, _) =>
            Task.FromResult<IReadOnlyList<ScrapeResult>>([new("item1", 1, true, 50, null, null)]), _ => Task.CompletedTask);
        Assert.Equal(1, await runner.RunAsync(fixture.Path, TextWriter.Null, TextWriter.Null));
        Assert.Equal("Partial", fixture.Db.Scalar("SELECT status FROM scrape_runs WHERE id!='run1'"));
        Assert.Equal("Worker returned no result", fixture.Db.Scalar("SELECT error FROM scrape_results WHERE source_id=2"));
        Assert.Equal("50.0000", fixture.Db.Scalar("SELECT current_price FROM tracked_items"));
    }

    [Theory]
    [InlineData("UPDATE tracked_items SET tracking_enabled=0")]
    [InlineData("UPDATE item_sources SET archived_at='now'")]
    [InlineData("UPDATE item_sources SET url=NULL")]
    [InlineData("UPDATE item_sources SET url='  '")]
    public async Task IneligibleItemsDoNotStartBrowserOrCreateRun(string setup)
    {
        using var fixture = new TestDatabase();
        fixture.Db.Execute(setup);
        var runner = new ScrapeRunner((_, _) => throw new InvalidOperationException("Unexpected fetch"),
            _ => throw new InvalidOperationException("Unexpected notification"));
        Assert.Equal(0, await runner.RunAsync(fixture.Path, TextWriter.Null, TextWriter.Null));
        Assert.Equal(1L, fixture.Db.Scalar("SELECT COUNT(*) FROM scrape_runs"));
    }

    [Fact]
    public async Task TrackingAndComparisonQuantityComeFromTheItem()
    {
        using var fixture = new TestDatabase();
        fixture.Db.Execute("""
            UPDATE tracked_items SET comparison_quantity='2.5';
            UPDATE item_sources SET scraping_enabled=0,default_quantity='10';
            """);
        var runner = new ScrapeRunner((jobs, _) =>
        {
            Assert.Equal("2.5", Assert.Single(jobs).ComparisonQuantity);
            return Task.FromResult<IReadOnlyList<ScrapeResult>>([new("item1", 1, true, 50, null, null)]);
        }, _ => Task.CompletedTask);

        Assert.Equal(0, await runner.RunAsync(fixture.Path, TextWriter.Null, TextWriter.Null));
        Assert.Equal("2.5000", fixture.Db.Scalar("SELECT quantity FROM price_history"));
        Assert.Equal("20.000000", fixture.Db.Scalar("SELECT current_unit_price FROM tracked_items"));
    }

    [Fact]
    public async Task ScheduleLogAndExitCodeDescribeFailedRun()
    {
        using var fixture = new TestDatabase();
        var runner = new ScrapeRunner((_, _) => Task.FromResult<IReadOnlyList<ScrapeResult>>([]),
            _ => Task.CompletedTask);
        var root = Path.GetDirectoryName(fixture.Path)!;
        Assert.Equal(1, await ScrapeLauncher.RunAsync(root, fixture.Path, runner));
        var logs = Path.Combine(root, "logs");
        Assert.Contains("Finished exit=1", File.ReadAllText(Path.Combine(logs, "scheduler.log")));
        Assert.Contains("failed=1", File.ReadAllText(Assert.Single(Directory.GetFiles(logs, "*.stdout.log"))));
        Assert.Single(Directory.GetFiles(logs, "*.stderr.log"));
    }

    [Fact]
    public async Task LauncherReportsMissingDatabaseWithoutCreatingOne()
    {
        using var fixture = new TestDatabase();
        var root = Path.GetDirectoryName(fixture.Path)!;
        var runner = new ScrapeRunner((_, _) => throw new InvalidOperationException("Unexpected fetch"),
            _ => Task.CompletedTask);
        var missing = Path.Combine(root, "data", "pricewatch.sqlite3");
        Assert.Equal(2, await ScrapeLauncher.RunAsync(root, missing, runner));
        Assert.False(File.Exists(missing));
        var logs = Path.Combine(root, "logs");
        Assert.Contains("SQLite database was not found", File.ReadAllText(Path.Combine(logs, "scheduler.log")));
        Assert.Empty(Directory.GetFiles(logs, "*.stdout.log"));
    }

    [Fact]
    public async Task ExistingByteRangeLockPreventsSecondRun()
    {
        using var fixture = new TestDatabase();
        using var locked = new FileStream(fixture.Path + ".scrape.lock", FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.ReadWrite);
        locked.Lock(0, 1);
        using var errors = new StringWriter();
        var runner = new ScrapeRunner((_, _) => throw new InvalidOperationException("Unexpected fetch"),
            _ => Task.CompletedTask);
        Assert.Equal(2, await runner.RunAsync(fixture.Path, TextWriter.Null, errors));
        Assert.Contains("Another scrape run holds the lock", errors.ToString());
    }
}
