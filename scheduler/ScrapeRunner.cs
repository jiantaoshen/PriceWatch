using Microsoft.Data.Sqlite;

namespace PriceWatch.Scheduler;

internal sealed class ScrapeRunner(
    Func<IReadOnlyList<ScrapeJob>, TextWriter, Task<IReadOnlyList<ScrapeResult>>> fetch,
    Func<IReadOnlyList<NotificationItem>, Task> deliver)
{
    public async Task<int> RunAsync(string database, TextWriter output, TextWriter errors)
    {
        try
        {
            if (!File.Exists(database))
            {
                await errors.WriteLineAsync($"Missing SQLite database: {database}");
                return 2;
            }

            using var runLock = OpenLock(database);
            using var db = new SqliteStore(database);
            var jobs = db.Query("""
                SELECT i.id,i.name,s.id,s.store,s.url,s.default_quantity FROM tracked_items i
                JOIN item_sources s ON s.item_id=i.id
                WHERE i.archived_at IS NULL AND i.tracking_enabled=1 AND s.archived_at IS NULL
                  AND s.scraping_enabled=1 AND s.url IS NOT NULL
                ORDER BY i.name,s.id
                """, row => new ScrapeJob(row.GetString(0), row.GetInt64(2), row.GetString(1),
                    row.GetString(3), row.GetString(4), row.GetString(5)));
            if (jobs.Count == 0)
            {
                await output.WriteLineAsync("No active sources with scraping enabled; nothing to do");
                return 0;
            }

            var id = Guid.NewGuid().ToString();
            var started = SqliteStore.Now();
            db.Execute("""
                INSERT INTO scrape_runs(id,started_at,status,total_items,successful,failed,suspicious)
                VALUES ($id,$started,'Running',$total,0,0,0)
                """, ("$id", id), ("$started", started), ("$total", jobs.Count));

            var results = (await fetch(jobs, errors)).GroupBy(result => (result.ItemId, result.SourceId))
                .ToDictionary(group => group.Key, group => group.Last());
            var store = new PriceStore(db);
            var successful = 0;
            var failed = 0;
            var suspicious = 0;
            foreach (var job in jobs)
            {
                results.TryGetValue((job.ItemId, job.SourceId), out var result);
                switch (db.InTransaction(() => store.Save(id, job, result)))
                {
                    case "Success": successful++; break;
                    case "Failed": failed++; break;
                    case "Suspicious": suspicious++; break;
                }
            }
            var accepted = successful + suspicious;
            var state = failed == 0 ? "Success" : accepted == 0 ? "Failed" : "Partial";
            db.Execute("""
                UPDATE scrape_runs SET finished_at=$now,status=$state,successful=$success,failed=$failed,
                    suspicious=$suspicious WHERE id=$id
                """, ("$now", SqliteStore.Now()), ("$state", state), ("$success", successful),
                ("$failed", failed), ("$suspicious", suspicious), ("$id", id));

            var notified = await PriceAlerts.SendAsync(db, started, deliver, errors);
            if (notified > 0)
                await output.WriteLineAsync($"Submitted Windows notifications for {notified} price alerts");
            await output.WriteLineAsync($"Run {id}: {state}, success={successful}, failed={failed}, suspicious={suspicious}");
            return failed == 0 ? 0 : 1;
        }
        catch (Exception error) when (error is SqliteException or IOException or InvalidOperationException
            or UnauthorizedAccessException or FormatException or OverflowException)
        {
            await errors.WriteLineAsync($"Scrape aborted: {error.Message}");
            return 2;
        }
    }

    private static FileStream OpenLock(string database)
    {
        var file = new FileStream(database + ".scrape.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
        try { file.Lock(0, 1); }
        catch (IOException error)
        {
            file.Dispose();
            throw new InvalidOperationException("Another scrape run holds the lock", error);
        }
        return file;
    }
}
