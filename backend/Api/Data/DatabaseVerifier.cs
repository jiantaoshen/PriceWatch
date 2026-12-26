using System.Text;
using FormCollection = Microsoft.AspNetCore.Http.FormCollection;

namespace PriceWatch.Scheduler;

internal static class DatabaseVerifier
{
    private static readonly (string Table, string Count)[] RequiredTables =
    [
        ("tracked_items", "SELECT COUNT(*) FROM tracked_items"),
        ("item_sources", "SELECT COUNT(*) FROM item_sources"),
        ("scrape_runs", "SELECT COUNT(*) FROM scrape_runs"),
        ("scrape_results", "SELECT COUNT(*) FROM scrape_results"),
        ("price_history", "SELECT COUNT(*) FROM price_history"),
        ("best_price_states", "SELECT COUNT(*) FROM best_price_states"),
        ("best_price_state_sources", "SELECT COUNT(*) FROM best_price_state_sources"),
        ("price_alert_events", "SELECT COUNT(*) FROM price_alert_events"),
    ];

    public static string Check(string path)
    {
        using var db = OpenSource(path);
        if (db.Scalar("PRAGMA integrity_check") is not "ok")
            throw new InvalidOperationException("SQLite integrity check failed.");
        CheckForeignKeys(db);

        var report = new StringBuilder();
        foreach (var (table, count) in RequiredTables)
        {
            if (db.Scalar("SELECT name FROM sqlite_master WHERE type='table' AND name=$name", ("$name", table)) is null)
                throw new InvalidOperationException($"Missing table: {table}");
            report.AppendLine($"{table}: {db.Scalar(count)}");
        }
        return report.Append("SQLite integrity and schema OK (read-only)").ToString();
    }

    public static string Smoke(string path)
    {
        using var source = OpenSource(path);
        var directory = Directory.CreateTempSubdirectory("pricewatch-smoke-");
        try
        {
            var copy = Path.Combine(directory.FullName, "test.sqlite3");
            File.Create(copy).Dispose();
            using var db = new SqliteStore(copy);
            // SQLite includes committed WAL pages that a plain file copy could miss.
            source.BackupTo(db);
            ExerciseWrites(db);
            CheckForeignKeys(db);
            return "CRUD smoke test OK — all writes were on a temporary copy";
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static SqliteStore OpenSource(string path) => File.Exists(path)
        ? new SqliteStore(path, readOnly: true)
        : throw new FileNotFoundException($"Database missing: {path}", path);

    private static void CheckForeignKeys(SqliteStore db)
    {
        if (db.Scalar("PRAGMA foreign_key_check") is not null)
            throw new InvalidOperationException("SQLite foreign key check failed.");
    }

    private static void ExerciseWrites(SqliteStore db)
    {
        var mutations = new PriceMutations(db);
        var name = $"Local smoke test {Guid.NewGuid():N}";
        var saved = mutations.Apply("save-item", new FormCollection(new()
        {
            ["name"] = name, ["currency"] = "SEK", ["store"] = "Test source",
        }));
        if (saved is not MutationSucceeded created)
            throw new InvalidOperationException("Smoke test product was rejected.");
        var item = created.ItemId;
        if (db.Scalar("SELECT id FROM item_sources WHERE item_id=$item", ("$item", item)) is not long source)
            throw new InvalidOperationException("Smoke test product insert/read failed.");

        // Exercise the real scrape persistence path on the copy, without a network request or notification.
        var run = Guid.NewGuid().ToString();
        var now = SqliteStore.Now();
        var job = new ScrapeJob(item, source, name, "Test source", "https://example.invalid/");
        var result = new ScrapeResult(item, source, true, 12.50, null, now);
        db.InTransaction(() =>
        {
            db.Execute("""
                INSERT INTO scrape_runs(id,started_at,finished_at,status,total_items,successful,failed)
                VALUES ($run,$now,$now,'Success',1,1,0)
                """, ("$run", run), ("$now", now));
            return new PriceStore(db).Save(run, job, result);
        });
        if (db.Scalar("""
            SELECT p.price FROM price_history p JOIN scrape_results r ON r.id=p.scrape_result_id
            WHERE p.item_id=$item AND r.run_id=$run AND r.result_status='Success'
            """, ("$item", item), ("$run", run)) is not "12.5000")
            throw new InvalidOperationException("Smoke test scrape insert/read failed.");
    }
}
