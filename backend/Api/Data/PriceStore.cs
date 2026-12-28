using System.Globalization;

namespace PriceWatch.Scheduler;

internal sealed class PriceStore(SqliteStore db)
{
    private const decimal Maximum = 10_000_000_000m;

    public (string Status, long? BestStateId) Save(string runId, ScrapeJob job, ScrapeResult? result)
    {
        var when = string.IsNullOrEmpty(result?.ObservedAt) ? SqliteStore.Now() : result.ObservedAt;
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
        // A listing may have changed (even changed back) while the browser was running.
        var resultId = db.Scalar("""
            INSERT INTO scrape_results(run_id,item_id,store,scraped_price,
               result_status,error,observed_at,created_at)
            SELECT $run,id,store,$price,$status,$error,$when,$now FROM tracked_items
            WHERE id=$item AND archived_at IS NULL AND listing_revision=$revision AND store=$store AND url=$url
            RETURNING id
            """, ("$run", runId), item, ("$revision", job.ListingRevision), ("$store", job.Store),
            ("$url", job.Url), storedPrice, ("$status", status), ("$error", error), observed, ("$now", SqliteStore.Now()));
        if (resultId is null) return ("Skipped", null);
        long? bestStateId = null;
        if (error is null && price is decimal accepted)
        {
            db.Execute("""
                INSERT INTO price_history(item_id,scrape_result_id,price,recorded_at)
                VALUES ($item,$result,$price,$when)
                """, item, ("$result", resultId), storedPrice, observed);
            bestStateId = RecordPrice(job.ItemId, accepted, when);
        }
        db.Execute("UPDATE tracked_items SET last_checked_at=$when,updated_at=$now WHERE id=$item",
            observed, ("$now", SqliteStore.Now()), item);
        return (status, bestStateId);
    }

    private static bool TryNumber(string text, out decimal result) =>
        decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out result);

    private long? RecordPrice(string itemId, decimal price, string when)
    {
        var item = ("$item", itemId);
        var time = ("$when", when);
        var priceText = price.ToString("F4", CultureInfo.InvariantCulture);
        var stored = ("$price", priceText);
        var summary = db.Row("SELECT current_price,lowest_price FROM tracked_items WHERE id=$item", item)
            ?? throw new InvalidOperationException("Missing product for scrape result.");
        // After a listing change the last price is still available in the chart.
        var current = summary["current_price"] as string;
        var lastPrice = current ?? db.Scalar("""
            SELECT price FROM best_price_states WHERE item_id=$item ORDER BY recorded_at DESC,id DESC LIMIT 1
            """, item) as string;
        var changed = lastPrice is not null && Parse(lastPrice) != price;
        var lowest = summary["lowest_price"] is string low && Parse(low) <= price ? low : priceText;
        db.Execute("""
            UPDATE tracked_items SET current_price=$price,lowest_price=$lowest,
              previous_price=CASE WHEN $changed THEN $last ELSE previous_price END,
              last_price_changed_at=CASE WHEN $changed THEN $when ELSE last_price_changed_at END,
              last_successful_price_at=$when
            WHERE id=$item
            """, stored, ("$lowest", lowest), ("$changed", changed), ("$last", lastPrice), time, item);

        if (current is not null && !changed) return null;
        return (long)db.Scalar("""
            INSERT INTO best_price_states(item_id,price,recorded_at)
            VALUES ($item,$price,$when) RETURNING id
            """, item, stored, time)!;
    }

    private static decimal Parse(string text) => decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
}
