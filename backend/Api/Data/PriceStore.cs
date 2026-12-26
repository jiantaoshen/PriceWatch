using System.Globalization;

namespace PriceWatch.Scheduler;

internal sealed class PriceStore(SqliteStore db)
{
    private const decimal Maximum = 10_000_000_000m;

    public string Save(string runId, ScrapeJob job, ScrapeResult? result)
    {
        var when = string.IsNullOrEmpty(result?.ObservedAt) ? SqliteStore.Now() : result.ObservedAt;
        var source = ("$source", job.SourceId);
        var item = ("$item", job.ItemId);
        var observed = ("$when", when);
        string? error = null;
        string? suspicious = null;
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

        if (error is null && price is decimal amount)
        {
            var prior = (string?)db.Scalar("""
                SELECT p.price FROM price_history p
                LEFT JOIN scrape_results r ON r.id=p.scrape_result_id
                WHERE p.source_id=$source AND COALESCE(r.review_status, '') != 'Rejected'
                ORDER BY p.recorded_at DESC,p.id DESC LIMIT 1
                """, source);
            var baseline = prior is null ? 0m : Parse(prior);
            if (baseline > 0)
            {
                var ratio = Math.Abs(amount / baseline - 1);
                if (ratio > 0.80m)
                    suspicious = $"Price changed by {Format(ratio * 100, 0)}%; saved as suspicious";
            }
        }

        var status = error is not null ? "Failed" : suspicious is not null ? "Suspicious" : "Success";
        var storedPrice = ("$price", price is decimal quote ? Format(quote, 4) : null);
        // The item or its source may have been archived while the browser was running.
        var resultId = db.Scalar("""
            INSERT INTO scrape_results(run_id,item_id,source_id,scraped_price,
               result_status,error,suspicious_reason,review_status,observed_at,created_at)
            SELECT $run,$item,$source,$price,$status,$error,$reason,'NotRequired',$when,$now
            FROM tracked_items i JOIN item_sources s ON s.item_id=i.id
            WHERE i.id=$item AND s.id=$source AND i.archived_at IS NULL AND s.archived_at IS NULL
            RETURNING id
            """, ("$run", runId), item, source, storedPrice, ("$status", status),
            ("$error", error), ("$reason", suspicious),
            observed, ("$now", SqliteStore.Now()));
        if (resultId is null) return "Skipped";
        if (error is null)
        {
            db.Execute("""
                INSERT INTO price_history(item_id,source_id,scrape_result_id,price,origin,recorded_at)
                VALUES ($item,$source,$result,$price,'Scrape',$when)
                """, item, source, ("$result", resultId), storedPrice, observed);
            BestPrices.Refresh(db, job.ItemId, when, "Automatic");
        }
        db.Execute("UPDATE tracked_items SET last_checked_at=$when,updated_at=$now WHERE id=$item",
            observed, ("$now", SqliteStore.Now()), item);
        return status;
    }

    private static bool TryNumber(string text, out decimal result) =>
        decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
    private static decimal Parse(string text) => decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    private static string Format(decimal number, int places) =>
        decimal.Round(number, places).ToString($"F{places}", CultureInfo.InvariantCulture);
}

internal static class BestPrices
{
    public static void Refresh(SqliteStore db, string itemId, string when, string cause)
    {
        var item = ("$item", itemId);
        var time = ("$when", when);
        var summary = db.Row("SELECT current_price FROM tracked_items WHERE id=$item", item)
            ?? throw new ArgumentException("Unknown item.");
        var offers = db.Query("""
            SELECT s.id,p.price FROM item_sources s
            JOIN price_history p ON p.id=(
              SELECT h.id FROM price_history h LEFT JOIN scrape_results r ON r.id=h.scrape_result_id
              WHERE h.source_id=s.id AND COALESCE(r.review_status, '') != 'Rejected'
              ORDER BY h.recorded_at DESC,h.id DESC LIMIT 1)
            WHERE s.item_id=$item AND s.archived_at IS NULL
            ORDER BY s.id
            """, row => new Offer(row.GetInt64(0), row.GetString(1)), item);
        if (offers.Count == 0)
        {
            db.Execute("""
                UPDATE tracked_items SET current_price=NULL,updated_at=$when WHERE id=$item
                """, time, item);
            return;
        }

        var sample = offers.MinBy(offer => offer.Price)!;
        if (summary["current_price"] is string old && Parse(old) != sample.Price)
        {
            db.Execute("""
                UPDATE tracked_items SET previous_price=current_price,last_price_changed_at=$when WHERE id=$item
                """, time, item);
        }
        db.Execute("""
            UPDATE tracked_items SET current_price=$price,
               last_successful_price_at=CASE WHEN $cause='PriceExcluded' THEN last_successful_price_at ELSE $when END,
               updated_at=$when WHERE id=$item
            """, ("$price", sample.PriceText),
            ("$cause", cause), time, item);

        var prior = db.Query("""
            SELECT id,price FROM best_price_states WHERE item_id=$item ORDER BY recorded_at DESC,id DESC LIMIT 1
            """, row => new BestState(row.GetInt64(0), Parse(row.GetString(1))), item).SingleOrDefault();
        var sources = offers.Where(offer => offer.Price == sample.Price).Select(offer => offer.SourceId).ToArray();
        if (prior is not null && prior.Price == sample.Price)
        {
            var priorSources = db.Query("""
                SELECT source_id FROM best_price_state_sources WHERE best_price_state_id=$state ORDER BY source_id
                """, row => row.GetInt64(0), ("$state", prior.Id));
            if (priorSources.SequenceEqual(sources))
                return;
        }
        var state = db.Scalar("""
            INSERT INTO best_price_states(item_id,price,cause,recorded_at)
            VALUES ($item,$price,$cause,$when) RETURNING id
            """, item, ("$price", sample.PriceText),
            ("$cause", cause), time);
        foreach (var sourceId in sources)
        {
            db.Execute("""
                INSERT INTO best_price_state_sources(item_id,best_price_state_id,source_id) VALUES ($item,$state,$source)
                """, item, ("$state", state), ("$source", sourceId));
        }
    }

    private static decimal Parse(string text) => decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);

    private sealed record Offer(long SourceId, string PriceText)
    {
        public decimal Price => Parse(PriceText);
    }
    private sealed record BestState(long Id, decimal Price);
}
