using System.Globalization;

namespace PriceWatch.Scheduler;

internal sealed class PriceStore(SqliteStore db)
{
    private const decimal Maximum = 10_000_000_000m;

    public (string Status, long? BestStateId) Save(string runId, ScrapeJob job, ScrapeResult? result)
    {
        var when = string.IsNullOrEmpty(result?.ObservedAt) ? SqliteStore.Now() : result.ObservedAt;
        var source = ("$source", job.SourceId);
        var item = ("$item", job.ItemId);
        var observed = ("$when", when);
        string? error = null;
        decimal? price = null;
        if (result?.Ok != true)
            error = result is null ? ScrapeErrors.NoResult
                : string.IsNullOrEmpty(result.Error) ? ScrapeErrors.NoPrice : ScrapeErrors.PublicMessage(result.Error);
        else if (result.Price is not double value || !TryNumber(value.ToString("R", CultureInfo.InvariantCulture), out var raw)
            || raw < 0 || raw > Maximum)
            error = ScrapeErrors.InvalidPrice;
        else
        {
            price = decimal.Round(raw, 4);
            if (price <= 0) error = ScrapeErrors.NonPositivePrice;
        }

        var status = error is null ? "Success" : "Failed";
        var storedPrice = ("$price", price?.ToString("F4", CultureInfo.InvariantCulture));
        // The item or its source may have been archived while the browser was running.
        var resultId = db.Scalar("""
            INSERT INTO scrape_results(run_id,item_id,source_id,scraped_price,
               result_status,error,observed_at,created_at)
            SELECT $run,$item,$source,$price,$status,$error,$when,$now
            FROM tracked_items i JOIN item_sources s ON s.item_id=i.id
            WHERE i.id=$item AND s.id=$source AND i.archived_at IS NULL AND s.archived_at IS NULL
            RETURNING id
            """, ("$run", runId), item, source, storedPrice, ("$status", status),
            ("$error", error), observed, ("$now", SqliteStore.Now()));
        if (resultId is null) return ("Skipped", null);
        long? bestStateId = null;
        if (error is null)
        {
            db.Execute("""
                INSERT INTO price_history(item_id,source_id,scrape_result_id,price,recorded_at)
                VALUES ($item,$source,$result,$price,$when)
                """, item, source, ("$result", resultId), storedPrice, observed);
            bestStateId = BestPrices.Refresh(db, job.ItemId, when);
        }
        db.Execute("UPDATE tracked_items SET last_checked_at=$when,updated_at=$now WHERE id=$item",
            observed, ("$now", SqliteStore.Now()), item);
        return (status, bestStateId);
    }

    private static bool TryNumber(string text, out decimal result) =>
        decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
}

internal static class BestPrices
{
    public static long? Refresh(SqliteStore db, string itemId, string when)
    {
        var item = ("$item", itemId);
        var time = ("$when", when);
        var summary = db.Row("SELECT current_price,lowest_price FROM tracked_items WHERE id=$item", item)
            ?? throw new ArgumentException("Unknown item.");
        var offers = db.Query("""
            SELECT s.id,p.price FROM item_sources s
            JOIN price_history p ON p.id=(
              SELECT h.id FROM price_history h WHERE h.source_id=s.id
              ORDER BY h.recorded_at DESC,h.id DESC LIMIT 1)
            WHERE s.item_id=$item AND s.archived_at IS NULL
            ORDER BY s.id
            """, row => new Offer(row.GetInt64(0), row.GetString(1)), item);
        if (offers.Count == 0)
        {
            db.Execute("""
                UPDATE tracked_items SET current_price=NULL,updated_at=$when WHERE id=$item
                """, time, item);
            return null;
        }

        var sample = offers.MinBy(offer => offer.Price)!;
        var prior = db.Query("""
            SELECT source_id,price FROM best_price_states WHERE item_id=$item ORDER BY recorded_at DESC,id DESC LIMIT 1
            """, row => new Offer(row.GetInt64(0), row.GetString(1)), item).SingleOrDefault();

        // A replacement source clears current_price until its first successful check.
        var lastPrice = summary["current_price"] as string ?? prior?.PriceText;
        var changed = lastPrice is not null && Parse(lastPrice) != sample.Price;
        var lowest = summary["lowest_price"] is string low && Parse(low) <= sample.Price ? low : sample.PriceText;
        db.Execute("""
            UPDATE tracked_items SET current_price=$price,lowest_price=$lowest,
              previous_price=CASE WHEN $changed THEN $last ELSE previous_price END,
              last_price_changed_at=CASE WHEN $changed THEN $when ELSE last_price_changed_at END,
              last_successful_price_at=$when,updated_at=$when
            WHERE id=$item
            """, ("$price", sample.PriceText), ("$lowest", lowest), ("$changed", changed), ("$last", lastPrice), time, item);

        if (prior is not null && prior.SourceId == sample.SourceId && prior.Price == sample.Price)
            return null;

        return (long)db.Scalar("""
            INSERT INTO best_price_states(item_id,source_id,price,recorded_at)
            VALUES ($item,$source,$price,$when) RETURNING id
            """, item, ("$source", sample.SourceId), ("$price", sample.PriceText), time)!;
    }

    private static decimal Parse(string text) => decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);

    private sealed record Offer(long SourceId, string PriceText)
    {
        public decimal Price => Parse(PriceText);
    }
}
