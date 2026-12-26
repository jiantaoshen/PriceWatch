namespace PriceWatch.Scheduler.Tests;

internal sealed class TestDatabase : IDisposable
{
    public const string Start = "2026-11-01T00:00:00+00:00";
    public const string Observed = "2026-11-01T12:00:00+00:00";
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("pricewatch-tests-");

    public string Path => System.IO.Path.Combine(folder.FullName, "copy.sqlite3");
    public SqliteStore Db { get; }
    public ScrapeJob Job { get; } = new("item1", 1, "Test", "Test Shop", "https://example.com");

    public TestDatabase()
    {
        PriceDatabase.EnsureCreated(Path);
        Db = new(Path);
        Db.Execute("""
            INSERT INTO tracked_items(id,item_type,name,currency,created_at,updated_at)
            VALUES ('item1','Product','Test','SEK','now','now');
            INSERT INTO item_sources(id,item_id,store,url,created_at,updated_at)
            VALUES (1,'item1','Test Shop','https://example.com','now','now');
            """);
        RegisterRun("run1");
    }

    public void RegisterRun(string id) => Db.Execute("""
        INSERT INTO scrape_runs(id,started_at,status,total_items,successful,failed)
        VALUES ($id,'now','Running',1,0,0)
        """, ("$id", id));

    public HashSet<(string ItemId, long StateId)> NewStates { get; } = [];

    public string Save(double? price, string id = "run1", string when = Observed, string? error = null)
    {
        var (status, stateId) = Db.InTransaction(() =>
            new PriceStore(Db).Save(id, Job, new("item1", 1, error is null, price, error, when)));
        NewStates.Clear();
        if (stateId is long created) NewStates.Add((Job.ItemId, created));
        return status;
    }

    public void SetBaseline() => Db.Execute("""
        INSERT INTO price_history(item_id,source_id,price,recorded_at)
        VALUES ('item1',1,'100.0000','2026-01-01T00:00:00+00:00')
        """);

    public void Dispose()
    {
        Db.Dispose();
        folder.Delete(recursive: true);
    }
}
