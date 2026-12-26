using Microsoft.Data.Sqlite;

namespace PriceWatch.Scheduler;

internal sealed class ScrapeRunner(
    Func<IReadOnlyList<ScrapeJob>, TextWriter, Task<WorkerRunResult>> fetch,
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
            if (!PriceDatabase.CanWrite(db))
            {
                await errors.WriteLineAsync(PriceDatabase.ReadOnlyMessage);
                return 2;
            }
            var jobs = db.Query("""
                SELECT i.id,i.name,s.id,s.store,s.url FROM tracked_items i
                JOIN item_sources s ON s.item_id=i.id
                WHERE i.archived_at IS NULL AND s.archived_at IS NULL
                  AND s.url IS NOT NULL AND TRIM(s.url)!=''
                ORDER BY i.name,s.id
                """, row => new ScrapeJob(row.GetString(0), row.GetInt64(2), row.GetString(1),
                    row.GetString(3), row.GetString(4)));
            if (jobs.Count == 0)
            {
                await output.WriteLineAsync("No active items with a source URL; nothing to do");
                return 0;
            }

            var id = Guid.NewGuid().ToString();
            var started = SqliteStore.Now();
            db.Execute("""
                INSERT INTO scrape_runs(id,started_at,status,total_items,successful,failed,suspicious)
                VALUES ($id,$started,'Running',$total,0,0,0)
                """, ("$id", id), ("$started", started), ("$total", jobs.Count));

            var (state, successful, failed, suspicious) = await RecordResultsAsync(db, id, jobs, errors);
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

    private async Task<RunSummary> RecordResultsAsync(
        SqliteStore db, string id, IReadOnlyList<ScrapeJob> jobs, TextWriter errors)
    {
        var successful = 0;
        var failed = 0;
        var suspicious = 0;
        var skipped = 0;
        try
        {
            var batch = await fetch(jobs, errors);
            IEnumerable<ScrapeResult> results = batch switch
            {
                WorkerCompleted completed => completed.Results,
                WorkerFailed error => await FailedResultsAsync(error.Message),
                WorkerTimedOut => await FailedResultsAsync(ScrapeErrors.Timeout),
            };
            var bySource = results.GroupBy(result => (result.ItemId, result.SourceId))
                .ToDictionary(group => group.Key, group => group.Last());
            var store = new PriceStore(db);
            foreach (var job in jobs)
            {
                bySource.TryGetValue((job.ItemId, job.SourceId), out var result);
                switch (db.InTransaction(() => store.Save(id, job, result)))
                {
                    case "Success": successful++; break;
                    case "Failed": failed++; break;
                    case "Suspicious": suspicious++; break;
                    case "Skipped": skipped++; break;
                }
            }
            var state = failed == 0 ? "Success" : successful + suspicious == 0 ? "Failed" : "Partial";
            var summary = new RunSummary(state, successful, failed, suspicious);
            Finish(db, id, summary);
            return summary;
        }
        catch
        {
            // Each source commits independently. Count unfinished sources as failed.
            var aborted = new RunSummary("Failed", successful, jobs.Count - skipped - successful - suspicious, suspicious);
            await TryRecordAbortAsync(db, id, aborted, errors);
            throw;
        }

        async Task<IEnumerable<ScrapeResult>> FailedResultsAsync(string message)
        {
            await errors.WriteLineAsync($"Run {id}: {message}");
            return jobs.Select(job => new ScrapeResult(job.ItemId, job.SourceId, false, null, message, null));
        }
    }

    private static async Task TryRecordAbortAsync(SqliteStore db, string id, RunSummary aborted, TextWriter errors)
    {
        try { Finish(db, id, aborted); }
        catch (SqliteException failure)
        {
            await errors.WriteLineAsync($"Could not mark run {id} as failed: {failure.Message}");
        }
    }

    private sealed record RunSummary(string State, int Successful, int Failed, int Suspicious);

    private static void Finish(SqliteStore db, string id, RunSummary summary) =>
        db.Execute("""
            UPDATE scrape_runs SET finished_at=$now,status=$state,successful=$success,failed=$failed,
                suspicious=$suspicious,total_items=$success+$failed+$suspicious WHERE id=$id AND status='Running'
            """, ("$now", SqliteStore.Now()), ("$state", summary.State), ("$success", summary.Successful),
            ("$failed", summary.Failed), ("$suspicious", summary.Suspicious), ("$id", id));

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
