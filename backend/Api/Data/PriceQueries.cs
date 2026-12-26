using System.Globalization;
using System.Text.Json.Serialization;
using Row = System.Collections.Generic.Dictionary<string, object?>;

namespace PriceWatch.Scheduler;

internal sealed record ResultPage<T>(long Page, bool HasNext, IReadOnlyList<T> Items);
internal sealed record ProductRow(Row Item, bool BelowTarget, string? ChangePercent);
internal sealed record ProductPage(long Page, bool HasNext, IReadOnlyList<ProductRow> Items, Row Counts);
internal sealed record ItemDetails(Row Item, IReadOnlyList<Row> Sources, IReadOnlyList<Row> ArchivedSources, IReadOnlyList<Row> BestHistory);
internal sealed record RunStats(long Total, long Successful, long Failed, long Suspicious);
internal sealed record RunOverview(
    ResultPage<Row> Runs, RunStats Stats,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SelectedId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ResultPage<Row>? Results);

internal sealed class PriceQueries(SqliteStore db)
{
    private const int PageSize = 10;
    internal const long MaxSafeInteger = 9_007_199_254_740_991;
    private const string Active = "archived_at IS NULL";
    private const string Current = "CAST(current_price AS REAL)";
    private const string Target = "CAST(target_price AS REAL)";
    private const string Previous = "CAST(previous_price AS REAL)";
    private const string Below = Current + " <= " + Target;
    private const string Drops = Current + " < " + Previous;
    private const string Increases = Current + " > " + Previous;
    private const string NameOrder = "lowercase(name), name, id";

    // Older trackers have no total on the snapshot. Use the listing observed at that time.
    private const string RecordedPrice = """
        (SELECT h.price FROM best_price_state_sources bs
         JOIN price_history h ON h.id=(
           SELECT p.id FROM price_history p
           WHERE p.source_id=bs.source_id AND p.recorded_at<=b.recorded_at
           ORDER BY p.recorded_at DESC,p.id DESC LIMIT 1)
         WHERE bs.best_price_state_id=b.id
         ORDER BY CAST(h.price AS REAL),h.id LIMIT 1)
        """;

    public ProductPage Products(string? filter, string? search, string? sort, string? page)
    {
        var condition = filter switch
        {
            "archived" => "archived_at IS NOT NULL",
            "below" => $"{Active} AND {Below}",
            "drops" => $"{Active} AND {Drops}",
            "increases" => $"{Active} AND {Increases}",
            _ => Active,
        };
        var order = sort switch
        {
            "price" => $"current_price IS NULL, {Current}, {NameOrder}",
            "gap" => $"current_price IS NULL, {Current} - COALESCE({Target}, 0), {NameOrder}",
            _ => NameOrder,
        };
        db.RegisterSearchFunction();
        var counts = db.Row($"""
            SELECT COUNT(*) FILTER (WHERE {Active}) AS active,
              COUNT(*) FILTER (WHERE archived_at IS NOT NULL) AS archived,
              COUNT(*) FILTER (WHERE {Active} AND {Below}) AS below,
              COUNT(*) FILTER (WHERE {Active} AND {Drops}) AS drops,
              COUNT(*) FILTER (WHERE {Active} AND {Increases}) AS increases
            FROM tracked_items
            """)!;
        var products = QueryPage(page, $"""
            SELECT * FROM (
              SELECT i.id,i.name,i.currency,i.current_price,
                i.previous_price,i.target_price,i.tracking_enabled,i.archived_at,
                (SELECT COUNT(*) FROM item_sources s WHERE s.item_id=i.id AND s.archived_at IS NULL) AS sources,
                (SELECT GROUP_CONCAT(s.store, ', ') FROM item_sources s
                 JOIN price_history p ON p.id=(
                   SELECT h.id FROM price_history h
                   LEFT JOIN scrape_results r ON r.id=h.scrape_result_id
                   WHERE h.source_id=s.id AND COALESCE(r.review_status,'')!='Rejected'
                   ORDER BY h.recorded_at DESC,h.id DESC LIMIT 1)
                 WHERE s.item_id=i.id AND s.archived_at IS NULL
                   AND CAST(p.price AS REAL)=CAST(i.current_price AS REAL)) AS current_stores
              FROM tracked_items i WHERE {condition}
            )
            WHERE $search='' OR INSTR(lowercase(name || ' ' || COALESCE(current_stores, '')), $search)>0
            ORDER BY {order}
            """, ("$search", search?.ToLowerInvariant() ?? ""));
        return new(products.Page, products.HasNext, products.Items.Select(item =>
        {
            var current = Number(item["current_price"]);
            var previous = Number(item["previous_price"]);
            var target = Number(item["target_price"]);
            var change = current is double price && previous is > 0
                ? ((price - previous.Value) / previous.Value * 100).ToString("F1", CultureInfo.InvariantCulture)
                : null;
            return new ProductRow(item, current is not null && target is not null && current <= target, change);
        }).ToArray(), counts);
    }

    public ItemDetails? Item(string id)
    {
        var parameter = ("$id", id);
        var item = db.Row("""
            SELECT id,item_type,name,currency,target_price,current_price,previous_price,check_interval_minutes,
              tracking_enabled,last_checked_at,last_successful_price_at,last_price_changed_at,archived_at,created_at,updated_at
            FROM tracked_items WHERE id=$id
            """, parameter);
        if (item is null) return null;

        var sources = db.Rows("""
            SELECT s.id,s.item_id,s.store,s.url,s.scraping_enabled,s.note,s.created_at,s.updated_at,s.archived_at,
              (SELECT p.price FROM price_history p
              LEFT JOIN scrape_results r ON r.id=p.scrape_result_id
              WHERE p.source_id=s.id AND COALESCE(r.review_status,'')!='Rejected'
              ORDER BY p.recorded_at DESC,p.id DESC LIMIT 1) AS last_price,
              (SELECT p.recorded_at FROM price_history p
              LEFT JOIN scrape_results r ON r.id=p.scrape_result_id
              WHERE p.source_id=s.id AND COALESCE(r.review_status,'')!='Rejected'
              ORDER BY p.recorded_at DESC,p.id DESC LIMIT 1) AS price_at
            FROM item_sources s WHERE s.item_id=$id AND s.archived_at IS NULL ORDER BY s.store
            """, parameter);
        var archived = db.Rows("""
            SELECT id,store,url,archived_at,scraping_enabled
            FROM item_sources WHERE item_id=$id AND archived_at IS NOT NULL
            ORDER BY archived_at DESC,id DESC
            """, parameter);
        var snapshotPrice = PriceDatabase.HasPriceSnapshots(db) ? "b.price" : RecordedPrice;
        var history = db.Rows($"""
            WITH snapshots AS (
              SELECT b.id,{snapshotPrice} AS price,b.recorded_at FROM best_price_states b WHERE b.item_id=$id
            )
            SELECT b.price,b.recorded_at FROM snapshots b
            WHERE EXISTS (
              SELECT 1 FROM best_price_state_sources bs
              JOIN price_history h ON h.id=(
                SELECT h2.id FROM price_history h2
                LEFT JOIN scrape_results r2 ON r2.id=h2.scrape_result_id
                WHERE h2.source_id=bs.source_id
                  AND h2.recorded_at<=b.recorded_at
                  AND COALESCE(r2.review_status,'')!='Rejected'
                ORDER BY h2.recorded_at DESC,h2.id DESC LIMIT 1)
              WHERE bs.best_price_state_id=b.id
                AND CAST(h.price AS REAL)=CAST(b.price AS REAL)
            )
            ORDER BY b.recorded_at,b.id
            """, parameter);
        return new(item, sources, archived, history);
    }

    public ResultPage<Row>? ItemHistory(string id, string? page)
    {
        var parameter = ("$id", id);
        if (db.Scalar("SELECT id FROM tracked_items WHERE id=$id", parameter) is null) return null;
        return QueryPage(page, """
            SELECT p.id,p.price,p.origin,p.recorded_at,s.store,
              r.result_status,r.suspicious_reason,
              CASE WHEN r.review_status='Rejected' THEN 1 ELSE 0 END AS excluded,
              r.reviewed_at AS excluded_at
            FROM price_history p JOIN item_sources s ON s.id=p.source_id
            LEFT JOIN scrape_results r ON r.id=p.scrape_result_id
            WHERE p.item_id=$id ORDER BY p.recorded_at DESC,p.id DESC
            """, parameter);
    }

    public RunOverview Runs(string? id, string? page, string? resultsPage)
    {
        var runs = QueryPage(page, """
            SELECT id,started_at,finished_at,status,total_items,successful,failed,suspicious
            FROM scrape_runs ORDER BY started_at DESC,id DESC
            """);
        var stats = db.Query("""
            SELECT (SELECT COUNT(*) FROM scrape_runs),successful,failed,suspicious
            FROM scrape_runs ORDER BY started_at DESC,id DESC LIMIT 1
            """, row => new RunStats(row.GetInt64(0), row.GetInt64(1), row.GetInt64(2), row.GetInt64(3)))
            .FirstOrDefault() ?? new(0, 0, 0, 0);
        var parameter = ("$id", id);
        if (string.IsNullOrEmpty(id) || db.Scalar("SELECT id FROM scrape_runs WHERE id=$id", parameter) is null)
            return new(runs, stats, null, null);

        var results = QueryPage(resultsPage, """
            SELECT r.id,r.result_status,r.scraped_price,r.error,r.suspicious_reason,
              r.observed_at,i.name,s.store
            FROM scrape_results r JOIN tracked_items i ON i.id=r.item_id
            LEFT JOIN item_sources s ON s.id=r.source_id
            WHERE r.run_id=$id ORDER BY i.name,r.id
            """, parameter);
        foreach (var row in results.Items)
            row["error"] = ScrapeErrors.PublicMessage(row["error"] as string);
        return new(runs, stats, id, results);
    }

    public ResultPage<Row> Alerts(string? page)
    {
        var prices = PriceDatabase.HasPriceSnapshots(db)
            ? "e.price,e.target_price"
            : $"{RecordedPrice} AS price,NULL AS target_price";
        return QueryPage(page, $"""
            SELECT e.id,{prices},e.status,CASE WHEN e.error IS NOT NULL THEN $message END AS error,
              e.created_at,e.sent_at,i.name,i.currency
            FROM price_alert_events e LEFT JOIN tracked_items i ON i.id=e.item_id
            LEFT JOIN best_price_states b ON b.id=e.best_price_state_id
            ORDER BY e.created_at DESC,e.id DESC
            """, ("$message", PriceAlerts.DeliveryError));
    }

    internal static long ReadPage(string? value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var page)
        && page >= 1 && page <= MaxSafeInteger / PageSize + 1 && page == Math.Truncate(page)
            ? (long)page
            : 1;

    private ResultPage<Row> QueryPage(string? requestedPage, string sql, params (string Name, object? Value)[] parameters)
    {
        var page = ReadPage(requestedPage);
        var rows = db.Rows(sql + " LIMIT $limit OFFSET $offset",
            [.. parameters, ("$limit", PageSize + 1), ("$offset", (page - 1) * PageSize)]);
        return new(page, rows.Count > PageSize, rows.Take(PageSize).ToArray());
    }

    private static double? Number(object? value) =>
        double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float,
            CultureInfo.InvariantCulture, out var number) ? number : null;
}
