namespace PriceWatch.Scheduler;

internal static class PriceDatabase
{
    public const string ReadOnlyMessage = "This tracker is read-only until its schema matches SqliteSchema.sql.";

    public static bool HasPriceSnapshots(SqliteStore db) =>
        db.Scalar("SELECT 1 FROM pragma_table_info('best_price_states') WHERE name='price'") is not null;

    // Keep older trackers readable, but never start a scrape before disabled items are archived.
    public static bool CanWrite(SqliteStore db) => HasPriceSnapshots(db) && db.Scalar("""
        SELECT 1 FROM pragma_table_info('tracked_items') WHERE name='tracking_enabled'
        UNION ALL
        SELECT 1 FROM pragma_table_info('item_sources') WHERE name='scraping_enabled'
        """) is null;

    // Only the web API bootstraps a missing database. Scheduled jobs still fail on a missing file.
    public static void EnsureCreated(string path)
    {
        if (File.Exists(path)) return;

        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);

        // Publish the fully initialized file without overwriting an existing or concurrently created DB.
        var temporary = Path.Combine(directory, $".pricewatch-{Guid.NewGuid():N}.sqlite3");
        using (File.Open(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        try
        {
            using var schema = typeof(PriceDatabase).Assembly.GetManifestResourceStream("PriceWatch.SqliteSchema.sql")
                ?? throw new InvalidOperationException("The PriceWatch database schema is missing.");
            using var reader = new StreamReader(schema);
            using (var db = new SqliteStore(temporary))
            {
                db.InTransaction(() => db.Execute(reader.ReadToEnd()));
            }

            try { File.Move(temporary, path, overwrite: false); }
            catch (IOException) when (File.Exists(path))
            {
                // Another instance published its database first. Keep it and discard our temporary file.
                return;
            }
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
