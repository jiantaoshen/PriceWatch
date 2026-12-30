using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Row = System.Collections.Generic.Dictionary<string, object?>;

namespace PriceWatch.Scheduler;

internal sealed record ResultPage<T>(long Page, bool HasNext, IReadOnlyList<T> Items);
internal sealed record ProductRow(Row Item, bool BelowTarget, string? ChangePercent);
internal sealed record ItemDetails(Row Item, IReadOnlyList<Row> BestHistory);
internal sealed record RunStats(long Total, long Successful, long Failed);
internal sealed record RunOverview(
    ResultPage<Row> Runs, RunStats Stats,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SelectedId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ResultPage<Row>? Results);

internal sealed class PriceQueries(SqliteStore db)
{
    private const int PageSize = 10;
    private const long MaxSafeInteger = 9_007_199_254_740_991;
    private const string Current = "CAST(current_price AS REAL)";
    private const string Target = "CAST(target_price AS REAL)";
    private const string Below = Current + " <= " + Target;
    private const string NameOrder = "lowercase(name), name, id";

    // Keep the preview valid across scrapes, but invalidate it on changes to the listing or product.
    private const string ChatFields = """
        SELECT id,name,store,url,currency,target_price AS targetPrice,archived_at AS archivedAt,
               current_price AS currentPrice,
               listing_revision AS listingRevision,created_at AS createdAt
        FROM tracked_items
        """;

    private static string Version(Row row)
    {
        var fields = row.Where(field => field.Key != "currentPrice").ToDictionary();
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(fields)));
    }

    public string? ChatVersion(string id) =>
        db.Row(ChatFields + " WHERE id=$id", ("$id", id)) is { } row ? Version(row) : null;

    public ResultPage<Row> ChatProducts(string search, bool includeArchived, string? page, bool archivedOnly = false)
    {
        var terms = search.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (terms.Length == 0) return new(1, false, []);
        db.RegisterSearchFunction();
        var result = QueryPage(page, ChatFields + """

            WHERE ($archived OR archived_at IS NULL)
              AND (NOT $archivedOnly OR archived_at IS NOT NULL)
              AND NOT EXISTS (
                SELECT 1 FROM json_each($terms) term
                WHERE instr(lowercase(name || ' ' || coalesce(store, '') || ' ' || tracked_items.id), term.value)=0
              )
            ORDER BY archived_at IS NOT NULL,lowercase(name),store,id
            """, ("$archived", includeArchived), ("$archivedOnly", archivedOnly), ("$terms", JsonSerializer.Serialize(terms)));
        foreach (var row in result.Items) row["version"] = Version(row);
        return result;
    }

    public ResultPage<ProductRow> Products(IReadOnlyList<string?> filters, string? search, string? sort, string? page)
    {
        var status = filters.Contains("archived") ? "archived_at IS NOT NULL" : "archived_at IS NULL";
        var order = sort switch
        {
            "price" => $"current_price IS NULL, {Current}, {NameOrder}",
            "gap" => $"current_price IS NULL, {Current} - COALESCE({Target}, 0), {NameOrder}",
            _ => NameOrder,
        };
        db.RegisterSearchFunction();
        var products = QueryPage(page, $"""
            SELECT id,name,currency,current_price,previous_price,lowest_price,target_price,archived_at,store
            FROM tracked_items WHERE {status} AND ($below=0 OR {Below})
              AND ($search='' OR INSTR(lowercase(name || ' ' || COALESCE(store, '')), $search)>0)
            ORDER BY {order}
            """, ("$below", filters.Contains("below")), ("$search", search?.ToLowerInvariant() ?? ""));
        return new(products.Page, products.HasNext, products.Items.Select(item =>
        {
            var current = Number(item["current_price"]);
            var previous = Number(item["previous_price"]);
            var target = Number(item["target_price"]);
            var change = current is double price && previous is > 0
                ? ((price - previous.Value) / previous.Value * 100).ToString("F1", CultureInfo.InvariantCulture)
                : null;
            return new ProductRow(item, current is not null && target is not null && current <= target, change);
        }).ToArray());
    }

    public ItemDetails? Item(string id)
    {
        var parameter = ("$id", id);
        var item = db.Row("""
            SELECT id,item_type,name,store,url,note,listing_revision,currency,target_price,
              current_price,previous_price,lowest_price,check_interval_minutes,last_checked_at,last_successful_price_at,last_price_changed_at,archived_at,created_at,updated_at
            FROM tracked_items WHERE id=$id
            """, parameter);
        if (item is null) return null;

        var history = db.Rows("""
            SELECT price,recorded_at FROM best_price_states
            WHERE item_id=$id ORDER BY recorded_at,id
            """, parameter);
        return new(item, history);
    }

    public RunOverview Runs(string? id, string? page, string? resultsPage)
    {
        var runs = QueryPage(page, """
            SELECT id,started_at,finished_at,status,total_items,successful,failed
            FROM scrape_runs ORDER BY started_at DESC,id DESC
            """);
        var stats = db.Query("""
            SELECT (SELECT COUNT(*) FROM scrape_runs),successful,failed
            FROM scrape_runs ORDER BY started_at DESC,id DESC LIMIT 1
            """, row => new RunStats(row.GetInt64(0), row.GetInt64(1), row.GetInt64(2)))
            .FirstOrDefault() ?? new(0, 0, 0);
        var parameter = ("$id", id);
        if (string.IsNullOrEmpty(id) || db.Scalar("SELECT id FROM scrape_runs WHERE id=$id", parameter) is null)
            return new(runs, stats, null, null);

        var results = QueryPage(resultsPage, """
            SELECT r.id,r.result_status,r.scraped_price,r.error,
              r.observed_at,i.name,r.store
            FROM scrape_results r JOIN tracked_items i ON i.id=r.item_id
            WHERE r.run_id=$id ORDER BY i.name,r.id
            """, parameter);
        foreach (var row in results.Items)
            row["error"] = ScrapeErrors.PublicMessage(row["error"] as string);
        return new(runs, stats, id, results);
    }

    public ResultPage<Row> Alerts(string? page) => QueryPage(page, """
        SELECT e.id,e.price,e.target_price,e.status,CASE WHEN e.error IS NOT NULL THEN $message END AS error,
          e.created_at,e.sent_at,i.name,i.currency
        FROM price_alert_events e JOIN tracked_items i ON i.id=e.item_id
        ORDER BY e.created_at DESC,e.id DESC
        """, ("$message", PriceAlerts.DeliveryError));

    private static long ReadPage(string? value) =>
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
