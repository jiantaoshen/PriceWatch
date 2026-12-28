using Microsoft.AspNetCore.Http;

namespace PriceWatch.Scheduler.Tests;

public class ScrapeRunnerTests
{
    private static Task<WorkerRunResult> Completed(params ScrapeResult[] results) =>
        Task.FromResult<WorkerRunResult>(new WorkerCompleted(results));

    private static void AddSecondProduct(SqliteStore db) => db.Execute("""
        INSERT INTO tracked_items(id,item_type,name,currency,store,url,created_at,updated_at)
        VALUES ('item2','Product','Test Two','SEK','Shop Two','https://shop.example','now','now')
        """);

    [Fact]
    public async Task LargeDropCountsAsSuccessAndDelivers()
    {
        using var fixture = new TestDatabase();
        fixture.SetBaseline();
        fixture.Db.Execute("UPDATE tracked_items SET target_price='20',current_price='100.0000'");
        using var output = new StringWriter();
        var delivered = 0;
        var runner = new ScrapeRunner((jobs, _) =>
        {
            Assert.Equal(fixture.Job, Assert.Single(jobs));
            return Completed(new ScrapeResult("item1", true, 10, null, null));
        }, items =>
        {
            Assert.Equal("10.0000", Assert.Single(items).Price);
            delivered++;
            return Task.CompletedTask;
        });

        Assert.Equal(0, await runner.RunAsync(fixture.Path, output, TextWriter.Null));
        Assert.Equal(1, delivered);
        Assert.Contains("success=1, failed=0", output.ToString());
        Assert.Equal("10.0000", fixture.Db.Scalar("SELECT current_price FROM tracked_items"));
        Assert.Equal("100.0000", fixture.Db.Scalar("SELECT previous_price FROM tracked_items"));
        Assert.Equal("Sent", fixture.Db.Scalar("SELECT status FROM price_alert_events"));
    }

    [Fact]
    public async Task PartialScanPreservesAcceptedPriceAndRecordsMissingResult()
    {
        using var fixture = new TestDatabase();
        AddSecondProduct(fixture.Db);
        var runner = new ScrapeRunner((_, _) =>
            Completed(new ScrapeResult("item1", true, 50, null, null)), _ => Task.CompletedTask);
        Assert.Equal(1, await runner.RunAsync(fixture.Path, TextWriter.Null, TextWriter.Null));
        var run = Assert.Single(fixture.Db.Rows("SELECT * FROM scrape_runs WHERE id!='run1'"));
        Assert.Equal("Partial", run["status"]);
        Assert.Equal(1L, run["successful"]);
        Assert.Equal(1L, run["failed"]);
        Assert.Equal(2L, run["total_items"]);
        Assert.Single(fixture.Db.Rows("SELECT id FROM price_history"));
        Assert.Equal("Worker returned no result", fixture.Db.Scalar("SELECT error FROM scrape_results WHERE item_id='item2'"));
        Assert.Equal("50.0000", fixture.Db.Scalar("SELECT current_price FROM tracked_items"));
    }

    [Theory]
    [InlineData(false, "Playwright worker is missing.")]
    [InlineData(true, "Playwright worker timed out.")]
    public async Task BatchFailureRecordsTheCauseForEveryProduct(bool timeout, string expected)
    {
        using var fixture = new TestDatabase();
        AddSecondProduct(fixture.Db);
        using var errors = new StringWriter();
        var worker = new WorkerClient(Path.GetDirectoryName(fixture.Path)!);
        var runner = new ScrapeRunner(timeout
            ? (_, _) => Task.FromResult<WorkerRunResult>(new WorkerTimedOut())
            : worker.RunAsync, _ => Task.CompletedTask);

        Assert.Equal(1, await runner.RunAsync(fixture.Path, TextWriter.Null, errors));
        Assert.Contains(expected, errors.ToString());
        Assert.Equal(2L, fixture.Db.Scalar("""
            SELECT failed FROM scrape_runs WHERE status='Failed' AND finished_at IS NOT NULL
            """));
        Assert.Equal(2L, fixture.Db.Scalar("""
            SELECT COUNT(*) FROM scrape_results WHERE result_status='Failed' AND error=$error
            """, ("$error", expected)));
        Assert.Equal(0L, fixture.Db.Scalar("SELECT COUNT(*) FROM price_history"));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    public async Task WriteFailureFinishesRunAndKeepsCommittedPrices(int rejectedItem, long committed)
    {
        using var fixture = new TestDatabase();
        var db = fixture.Db;
        AddSecondProduct(db);
        db.Execute("""
            CREATE TRIGGER reject_result BEFORE INSERT ON scrape_results
            WHEN NEW.store = 'Rejected'
            BEGIN SELECT RAISE(ABORT, 'simulated write failure'); END;
            """);
        db.Execute("UPDATE tracked_items SET store='Rejected' WHERE id=$id", ("$id", $"item{rejectedItem}"));
        var runner = new ScrapeRunner((_, _) => Completed(
            new("item1", true, 50, null, null),
            new("item2", true, 60, null, null)), _ => Task.CompletedTask);
        using var errors = new StringWriter();

        Assert.Equal(2, await runner.RunAsync(fixture.Path, TextWriter.Null, errors));
        Assert.Contains("simulated write failure", errors.ToString());
        var run = Assert.Single(db.Rows("SELECT * FROM scrape_runs WHERE id!='run1'"));
        Assert.Equal("Failed", run["status"]);
        Assert.NotNull(run["finished_at"]);
        Assert.Equal(committed, run["successful"]);
        Assert.Equal(2 - committed, run["failed"]);
        Assert.Equal(committed, db.Scalar("SELECT COUNT(*) FROM price_history"));
        Assert.Equal(committed, db.Scalar("SELECT COUNT(*) FROM scrape_results"));
        Assert.Equal("Running", db.Scalar("SELECT status FROM scrape_runs WHERE id='run1'"));
    }

    [Fact]
    public async Task FailedStatusUpdateDoesNotHideOriginalFailure()
    {
        using var fixture = new TestDatabase();
        fixture.Db.Execute("""
            CREATE TRIGGER reject_finish BEFORE UPDATE ON scrape_runs
            BEGIN SELECT RAISE(ABORT, 'status write failed'); END;
            """);
        var runner = new ScrapeRunner((_, _) => throw new IOException("fetch interrupted"), _ => Task.CompletedTask);
        using var errors = new StringWriter();

        Assert.Equal(2, await runner.RunAsync(fixture.Path, TextWriter.Null, errors));
        Assert.Contains("fetch interrupted", errors.ToString());
        Assert.Contains("status write failed", errors.ToString());
    }

    [Fact]
    public async Task AlertStorageFailureDoesNotReclassifyCompletedRun()
    {
        using var fixture = new TestDatabase();
        fixture.Db.Execute("UPDATE tracked_items SET target_price='100'; DROP TABLE price_alert_events;");
        var runner = new ScrapeRunner((_, _) => Completed(new ScrapeResult("item1", true, 50, null, null)),
            _ => Task.CompletedTask);
        using var errors = new StringWriter();

        Assert.Equal(2, await runner.RunAsync(fixture.Path, TextWriter.Null, errors));
        Assert.Contains("price_alert_events", errors.ToString());
        Assert.Equal("Success", fixture.Db.Scalar("SELECT status FROM scrape_runs WHERE id!='run1'"));
    }

    [Theory]
    [InlineData("UPDATE tracked_items SET archived_at='now'")]
    [InlineData("UPDATE tracked_items SET store=NULL,url=NULL")]
    [InlineData("UPDATE tracked_items SET url=NULL")]
    [InlineData("UPDATE tracked_items SET url='  '")]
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
    public async Task ArchivingPausesChecksAndRestoringResumesThemWithTheSameListing()
    {
        using var fixture = new TestDatabase();
        var mutations = new PriceMutations(fixture.Db);
        var form = new FormCollection(new() { ["id"] = "item1" });
        var checks = 0;
        var runner = new ScrapeRunner((jobs, _) =>
        {
            checks++;
            Assert.Equal(fixture.Job, Assert.Single(jobs));
            return Completed(new ScrapeResult("item1", true, 50, null, null));
        }, _ => Task.CompletedTask);

        Assert.IsType<MutationSucceeded>(mutations.Apply("archive-item", form).Value);
        Assert.Equal(0, await runner.RunAsync(fixture.Path, TextWriter.Null, TextWriter.Null));
        Assert.Equal(0, checks);
        Assert.Equal(1L, fixture.Db.Scalar("SELECT COUNT(*) FROM scrape_runs"));

        Assert.IsType<MutationSucceeded>(mutations.Apply("restore-item", form).Value);
        Assert.Equal(0, await runner.RunAsync(fixture.Path, TextWriter.Null, TextWriter.Null));
        Assert.Equal(1, checks);
        Assert.Equal("50.0000", fixture.Db.Scalar("SELECT price FROM price_history"));
        Assert.Equal("50.0000", fixture.Db.Scalar("SELECT current_price FROM tracked_items"));
    }

    [Fact]
    public async Task FailedFirstCheckAtAnotherStoreKeepsHistoryAndWaitsForANewPrice()
    {
        using var fixture = new TestDatabase();
        fixture.Save(10);
        fixture.RegisterRun("rise");
        fixture.Save(15, "rise");
        var form = new FormCollection(new()
        {
            ["id"] = "item1", ["name"] = "Test", ["currency"] = "SEK",
            ["store"] = "Another shop", ["listing_revision"] = "0",
        });
        Assert.IsType<MutationSucceeded>(new PriceMutations(fixture.Db).Apply("save-item", form).Value);
        var runner = new ScrapeRunner((jobs, _) =>
        {
            Assert.Equal("Another shop", Assert.Single(jobs).Store);
            return Completed(new ScrapeResult("item1", false, null, "timeout", null));
        }, _ => throw new InvalidOperationException("Unexpected notification"));

        Assert.Equal(1, await runner.RunAsync(fixture.Path, TextWriter.Null, TextWriter.Null));
        var details = new PriceQueries(fixture.Db).Item("item1")!;
        Assert.Null(details.Item["current_price"]);
        Assert.Equal("10.0000", details.Item["previous_price"]);
        Assert.Equal("10.0000", details.Item["lowest_price"]);
        Assert.Equal(2, details.BestHistory.Count);
        Assert.Equal(2L, fixture.Db.Scalar("SELECT COUNT(*) FROM price_history"));
        Assert.Equal("Another shop", fixture.Db.Scalar("SELECT store FROM scrape_results WHERE result_status='Failed'"));
    }

    [Fact]
    public async Task ChangingTheUrlAndChangingItBackDuringFetchDiscardsTheOldJob()
    {
        using var fixture = new TestDatabase();
        var runner = new ScrapeRunner((_, _) =>
        {
            var mutations = new PriceMutations(fixture.Db);
            foreach (var (revision, url) in new[] { ("0", "https://example.org"), ("1", fixture.Job.Url) })
            {
                var form = new FormCollection(new()
                {
                    ["id"] = "item1", ["name"] = "Test", ["currency"] = "SEK", ["target_price"] = "100",
                    ["listing_revision"] = revision, ["url"] = url,
                });
                Assert.IsType<MutationSucceeded>(mutations.Apply("save-item", form).Value);
            }
            return Completed(new ScrapeResult("item1", true, 50, null, null));
        }, _ => throw new InvalidOperationException("Unexpected notification"));

        Assert.Equal(0, await runner.RunAsync(fixture.Path, TextWriter.Null, TextWriter.Null));
        Assert.Empty(fixture.Db.Rows("SELECT id FROM scrape_results"));
        Assert.Empty(fixture.Db.Rows("SELECT id FROM price_history"));
        Assert.Null(fixture.Db.Scalar("SELECT current_price FROM tracked_items"));
    }

    [Theory]
    [InlineData("archive-item")]
    [InlineData("delete-item")]
    public async Task ArchivingOrDeletingDuringFetchDiscardsTheQuoteAndSuppressesAlerts(string operation)
    {
        using var fixture = new TestDatabase();
        fixture.Db.Execute("UPDATE tracked_items SET target_price='100'");
        var runner = new ScrapeRunner((_, _) =>
        {
            var form = new FormCollection(new() { ["id"] = "item1" });
            Assert.IsType<MutationSucceeded>(new PriceMutations(fixture.Db).Apply(operation, form).Value);
            return Completed(new ScrapeResult("item1", true, 50, null, null));
        }, _ => throw new InvalidOperationException("Unexpected notification"));

        Assert.Equal(0, await runner.RunAsync(fixture.Path, TextWriter.Null, TextWriter.Null));
        Assert.Equal(0L, fixture.Db.Scalar("SELECT total_items FROM scrape_runs WHERE id!='run1'"));
        Assert.Empty(fixture.Db.Rows("SELECT id FROM scrape_results"));
        Assert.Empty(fixture.Db.Rows("SELECT id FROM price_history"));
        Assert.Null(fixture.Db.Scalar("SELECT last_checked_at FROM tracked_items"));
    }

    [Fact]
    public async Task ScheduleLogAndExitCodeDescribeFailedRun()
    {
        using var fixture = new TestDatabase();
        var runner = new ScrapeRunner((_, _) => Completed(),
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
