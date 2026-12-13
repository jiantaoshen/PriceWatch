namespace PriceWatch.Scheduler.Tests;

internal sealed class TestDatabase : IDisposable
{
    public const string Start = "2026-11-01T00:00:00+00:00";
    public const string Observed = "2026-11-01T12:00:00+00:00";
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("pricewatch-tests-");

    public string Path => System.IO.Path.Combine(folder.FullName, "copy.sqlite3");
    public SqliteStore Db { get; }
    public ScrapeJob Job { get; } = new("item1", 1, "Test", "Test Shop", "https://example.com", "1");

    public TestDatabase()
    {
        File.Create(Path).Dispose();
        Db = new(Path);
        Db.Execute(File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "SqliteSchema.sql")));
        Db.Execute("""
            INSERT INTO tracked_items(id,item_type,name,currency,comparison_quantity,tracking_enabled,created_at,updated_at)
            VALUES ('item1','Product','Test','SEK','1',1,'now','now');
            INSERT INTO item_sources(id,item_id,store,url,scraping_enabled,default_quantity,created_at,updated_at)
            VALUES (1,'item1','Test Shop','https://example.com',1,'1','now','now');
            """);
        RegisterRun("run1");
    }

    public void RegisterRun(string id) => Db.Execute("""
        INSERT INTO scrape_runs(id,started_at,status,total_items,successful,failed,suspicious)
        VALUES ($id,'now','Running',1,0,0,0)
        """, ("$id", id));

    public string Save(double? price, string id = "run1", string when = Observed, string? error = null) =>
        Db.InTransaction(() => new PriceStore(Db).Save(id, Job, new("item1", 1, error is null, price, error, when)));

    public void SetBaseline() => Db.Execute("""
        INSERT INTO price_history(item_id,source_id,price,quantity,unit_price,origin,recorded_at)
        VALUES ('item1',1,'100.0000','1.0000','100.000000','Manual','2026-01-01T00:00:00+00:00')
        """);

    public void Dispose()
    {
        Db.Dispose();
        folder.Delete(recursive: true);
    }
}
