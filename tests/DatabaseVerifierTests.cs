using Microsoft.Data.Sqlite;

namespace PriceWatch.Scheduler.Tests;

public sealed class DatabaseVerifierTests
{
    private static byte[] ReadSource(string path)
    {
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    [Fact]
    public void ReportsAllSevenTablesWithoutChangingTheSource()
    {
        using var fixture = new TestDatabase();
        var original = ReadSource(fixture.Path);
        var report = DatabaseVerifier.Check(fixture.Path);

        Assert.Contains("tracked_items: 1", report);
        Assert.Contains("item_sources: 1", report);
        Assert.Contains("price_history: 0", report);
        Assert.Contains("best_price_states: 0", report);
        Assert.Equal(7, report.Split(Environment.NewLine).Count(line => line.Contains(':')));
        Assert.Equal(original, ReadSource(fixture.Path));
        using var source = new SqliteStore(fixture.Path, readOnly: true);
        var error = Assert.Throws<SqliteException>(() => source.Execute("UPDATE tracked_items SET name='changed'"));
        Assert.Equal(8, error.SqliteErrorCode); // SQLITE_READONLY
    }

    [Fact]
    public void NeitherCommandCreatesAMissingDatabase()
    {
        using var fixture = new TestDatabase();
        var missing = fixture.Path + ".missing";
        Assert.Throws<FileNotFoundException>(() => DatabaseVerifier.Check(missing));
        Assert.Throws<FileNotFoundException>(() => DatabaseVerifier.Smoke(missing));
        Assert.False(File.Exists(missing));
    }

    [Fact]
    public void ReportsMissingTablesAndBrokenForeignKeys()
    {
        using var fixture = new TestDatabase();
        fixture.Db.Execute("DROP TABLE price_alert_events");
        var missing = Assert.Throws<InvalidOperationException>(() => DatabaseVerifier.Check(fixture.Path));
        Assert.Contains("price_alert_events", missing.Message);

        fixture.Db.Execute("PRAGMA foreign_keys=OFF; UPDATE item_sources SET item_id='missing'");
        var broken = Assert.Throws<InvalidOperationException>(() => DatabaseVerifier.Check(fixture.Path));
        Assert.Contains("foreign key", broken.Message);
    }

    [Fact]
    public void SmokeTestWritesOnlyToTheSnapshot()
    {
        using var fixture = new TestDatabase();
        var original = ReadSource(fixture.Path);
        Assert.Contains("smoke test OK", DatabaseVerifier.Smoke(fixture.Path));
        Assert.Equal(original, ReadSource(fixture.Path));
        Assert.Equal(1L, fixture.Db.Scalar("SELECT COUNT(*) FROM tracked_items"));
        Assert.Equal(0L, fixture.Db.Scalar("SELECT COUNT(*) FROM price_history"));
    }

    [Fact]
    public void SnapshotIncludesCommittedWalChangesAndIsolatesFailedWrites()
    {
        using var fixture = new TestDatabase();
        Assert.Equal("wal", fixture.Db.Scalar("PRAGMA journal_mode=WAL"));
        fixture.Db.Execute("PRAGMA wal_autocheckpoint=0");
        fixture.Db.Execute("""
            CREATE TRIGGER reject_price BEFORE INSERT ON price_history
            BEGIN SELECT RAISE(FAIL, 'test price rejected'); END
            """);
        Assert.True(File.Exists(fixture.Path + "-wal"));
        var error = Assert.Throws<SqliteException>(() => DatabaseVerifier.Smoke(fixture.Path));
        Assert.Contains("test price rejected", error.Message);
        Assert.Equal(1L, fixture.Db.Scalar("SELECT COUNT(*) FROM tracked_items"));
        Assert.Equal(1L, fixture.Db.Scalar("SELECT COUNT(*) FROM item_sources"));
    }
}
