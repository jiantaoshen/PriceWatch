namespace PriceWatch.Scheduler.Tests;

public class PriceDatabaseTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("pricewatch-setup-");

    [Fact]
    public void FirstStartCreatesAnEmptyUsableDatabase()
    {
        var path = ScrapeLauncher.GetDatabasePath(folder.FullName, null);
        PriceDatabase.EnsureCreated(path);
        using var db = new SqliteStore(path);
        Assert.Equal(8L, db.Scalar("SELECT COUNT(*) FROM sqlite_master WHERE type='table'"));
        Assert.Equal("ok", db.Scalar("PRAGMA integrity_check"));
        Assert.Empty(db.Rows("PRAGMA foreign_key_check"));
        var queries = new PriceQueries(db);
        Assert.Empty(queries.Products(null, null, null, null).Items);
        Assert.Empty(queries.Runs(null, null, null).Runs.Items);
        Assert.Empty(queries.Alerts(null).Items);
    }

    [Fact]
    public void CancelledRequestRollsBackBeforeCommit()
    {
        using var fixture = new TestDatabase();
        using var cancellation = new CancellationTokenSource();
        using var db = new SqliteStore(fixture.Path, cancellation.Token);
        Assert.Throws<OperationCanceledException>(() => db.InTransaction(() =>
        {
            var changed = db.Execute("UPDATE tracked_items SET name='Cancelled'");
            cancellation.Cancel();
            return changed;
        }));
        Assert.Equal("Test", fixture.Db.Scalar("SELECT name FROM tracked_items WHERE id='item1'"));
        Assert.Throws<OperationCanceledException>(() => db.Scalar("SELECT 1"));
    }

    [Fact]
    public void RepeatedStartupLeavesExistingContentsUntouched()
    {
        var path = Path.Combine(folder.FullName, "custom", "tracker.sqlite3");
        PriceDatabase.EnsureCreated(path);
        using (var db = new SqliteStore(path))
            db.Execute("INSERT INTO scrape_runs(id,started_at,status,total_items,successful,failed,suspicious) VALUES ('old','now','Success',0,0,0,0)");
        var original = File.ReadAllBytes(path);
        PriceDatabase.EnsureCreated(path);
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Fact]
    public void ExistingUnrecognizedFileIsNeverReplaced()
    {
        var path = Path.Combine(folder.FullName, "existing.sqlite3");
        File.WriteAllText(path, "preserve");
        PriceDatabase.EnsureCreated(path);
        Assert.Equal("preserve", File.ReadAllText(path));
    }

    public void Dispose() => folder.Delete(recursive: true);
}
