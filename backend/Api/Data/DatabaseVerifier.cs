using System.Globalization;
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
                throw new InvalidOperationException($"Missing migrated table: {table}");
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
            if (!PriceDatabase.HasPriceSnapshots(db)) throw new InvalidOperationException(PriceDatabase.ReadOnlyMessage);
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
            ["name"] = name, ["currency"] = "SEK", ["store"] = "Test source", ["tracking_enabled"] = "on",
        }));
        if (saved is not MutationSucceeded)
            throw new InvalidOperationException("Smoke test product was rejected.");
        var source = db.Row("""
            SELECT s.item_id, s.id FROM item_sources s JOIN tracked_items i ON i.id=s.item_id WHERE i.name=$name
            """, ("$name", name)) ?? throw new InvalidOperationException("Smoke test product insert/read failed.");
        var item = (string)source["item_id"]!;
        var added = mutations.Apply("add-price", new FormCollection(new()
        {
            ["item_id"] = item, ["source_id"] = Convert.ToString(source["id"], CultureInfo.InvariantCulture),
            ["price"] = "12.50",
        }));
        if (added is not MutationSucceeded ||
            db.Scalar("SELECT COUNT(*) FROM price_history WHERE item_id=$item", ("$item", item)) is not 1L)
            throw new InvalidOperationException("Smoke test price insert/read failed.");
    }
}
