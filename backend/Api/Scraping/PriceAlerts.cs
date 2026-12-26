namespace PriceWatch.Scheduler;

internal static class PriceAlerts
{
    public const string DeliveryError = "Windows notification failed. Check your desktop session and notification settings.";

    public static async Task<int> SendAsync(SqliteStore db, string started,
        IReadOnlySet<(string ItemId, long StateId)> newStates,
        Func<IReadOnlyList<NotificationItem>, Task> deliver, TextWriter errors)
    {
        if (newStates.Count == 0) return 0;

        var candidates = db.Query("""
            SELECT b.id,b.item_id,i.name,b.price,i.target_price,i.currency
            FROM best_price_states b JOIN tracked_items i ON i.id=b.item_id
            WHERE b.recorded_at >= $started
              AND i.archived_at IS NULL AND i.current_price IS NOT NULL
              AND CAST(i.current_price AS REAL)=CAST(b.price AS REAL)
              AND i.target_price IS NOT NULL AND CAST(b.price AS REAL)<=CAST(i.target_price AS REAL)
              AND b.id=(SELECT MAX(id) FROM best_price_states WHERE item_id=i.id)
            """, row => new Candidate(row.GetInt64(0), row.GetString(1),
                new(row.GetString(2), row.GetString(3), row.GetString(4), row.GetString(5))), ("$started", started));
        // Source changes may also create states while the scraper is running.
        candidates.RemoveAll(candidate => !newStates.Contains((candidate.ItemId, candidate.Id)));
        if (candidates.Count == 0)
            return 0;

        // Keep the unique event claim committed before submitting to the desktop.
        var pending = db.InTransaction(() => candidates.Where(candidate => db.Execute("""
            INSERT OR IGNORE INTO price_alert_events(item_id,best_price_state_id,price,target_price,status,created_at)
            SELECT item_id,id,$price,$target,'Pending',$now
            FROM best_price_states WHERE item_id=$item AND id=$id
            """, ("$item", candidate.ItemId), ("$id", candidate.Id), ("$price", candidate.Item.Price),
            ("$target", candidate.Item.Target), ("$now", SqliteStore.Now())) == 1).ToArray());
        if (pending.Length == 0)
            return 0;

        string? error = null;
        try { await deliver(pending.Select(candidate => candidate.Item).ToArray()); }
        catch (Exception failure)
        {
            error = DeliveryError;
            await errors.WriteLineAsync($"Windows price notification failed: {failure}");
        }

        var sentAt = error is null ? SqliteStore.Now() : null;
        return db.InTransaction(() =>
        {
            foreach (var candidate in pending)
            {
                db.Execute("""
                    UPDATE price_alert_events SET status=$status,sent_at=$sent,error=$error
                    WHERE item_id=$item AND best_price_state_id=$id AND status='Pending'
                    """, ("$status", error is null ? "Sent" : "Failed"), ("$sent", sentAt), ("$error", error),
                    ("$item", candidate.ItemId), ("$id", candidate.Id));
            }
            return error is null ? pending.Length : 0;
        });
    }

    private sealed record Candidate(long Id, string ItemId, NotificationItem Item);
}
