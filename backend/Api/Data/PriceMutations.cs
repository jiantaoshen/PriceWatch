using System.Globalization;

namespace PriceWatch.Scheduler;

internal enum MutationFailure { Invalid, NotFound, Conflict }

// Only fixed, client-safe messages belong in this exception.
internal sealed class PriceMutationException(string message, MutationFailure failure = MutationFailure.Invalid)
    : Exception(message)
{
    public MutationFailure Failure { get; } = failure;
}

internal sealed partial class PriceMutations(SqliteStore db)
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private sealed record Source(string Store, string? Url, int Enabled, string Quantity, string? Note);

    public string? Apply(string operation, IFormCollection form) => db.InTransaction(() => operation switch
    {
        "save-item" => Detail(SaveItem(form)),
        "archive-item" => SetArchived(Required(form, "id"), true),
        "restore-item" => SetArchived(Required(form, "id"), false),
        "add-source" => Detail(AddSource(form, null)),
        "replace-source" => Detail(AddSource(form, CurrentSourceId(form))),
        "add-price" => Detail(AddManualPrice(form)),
        "archive-source" => Detail(ChangeSource(form, false)),
        "restore-source" => Detail(ChangeSource(form, true)),
        "exclude-price" => ExcludePrice(form),
        _ => null,
    });

    private string AddManualPrice(IFormCollection form)
    {
        var item = Value(form, "item_id");
        var source = Id(Value(form, "source_id"));
        var price = Price(Value(form, "price"));
        var quantity = Quantity(Value(form, "quantity"));
        if (string.IsNullOrEmpty(item) || source is null || price is null)
            throw new PriceMutationException("Invalid price entry.");
        var itemParameter = ("$item", item);
        var sourceParameter = ("$source", source.Value);
        if (db.Scalar("SELECT id FROM item_sources WHERE id=$source AND item_id=$item AND archived_at IS NULL",
            sourceParameter, itemParameter) is null)
            throw new PriceMutationException("Source does not belong to this item.");
        var now = Now();
        db.Execute("""
            INSERT INTO price_history (item_id,source_id,price,quantity,unit_price,origin,recorded_at)
            VALUES ($item,$source,$price,$quantity,$unit,'Manual',$now)
            """, itemParameter, sourceParameter, ("$price", price.Value.ToString("F4", Invariant)),
            ("$quantity", quantity.ToString("F4", Invariant)), ("$unit", (price.Value / quantity).ToString("F6", Invariant)),
            ("$now", now));
        BestPrices.Refresh(db, item, now, "Manual");
        return item;
    }

    private string ExcludePrice(IFormCollection form)
    {
        var item = Required(form, "item_id");
        var price = Id(Value(form, "price_id")) ?? throw new PriceMutationException("Invalid price history entry.");
        var parameter = ("$item", item);
        var result = db.Scalar("""
            SELECT p.scrape_result_id FROM price_history p
            JOIN scrape_results r ON r.id=p.scrape_result_id
            WHERE p.id=$price AND p.item_id=$item AND r.result_status='Suspicious'
            """, ("$price", price), parameter) ?? throw new PriceMutationException("Active suspicious price not found.", MutationFailure.NotFound);
        var now = Now();
        if (db.Execute("""
            UPDATE scrape_results SET review_status='Rejected',reviewed_at=$now
            WHERE id=$id AND review_status!='Rejected'
            """, ("$now", now), ("$id", result)) == 0)
            throw new PriceMutationException("Price was already excluded.", MutationFailure.Conflict);
        BestPrices.Refresh(db, item, now, "PriceExcluded");
        db.Execute("""
            UPDATE tracked_items SET previous_price=NULL,previous_quantity=NULL,previous_unit_price=NULL,
              last_price_changed_at=NULL,last_successful_price_at=(
                SELECT MAX(p.recorded_at) FROM price_history p JOIN item_sources s ON s.id=p.source_id
                LEFT JOIN scrape_results r ON r.id=p.scrape_result_id
                WHERE p.item_id=$item AND s.archived_at IS NULL AND COALESCE(r.review_status,'')!='Rejected'
              ),updated_at=$now WHERE id=$item
            """, parameter, ("$now", now));
        var page = PriceQueries.ReadPage(Value(form, "page"));
        return page > 1 ? $"{Detail(item)}?page={page}" : Detail(item);
    }

    private static long CurrentSourceId(IFormCollection form)
    {
        var value = Value(form, "current_source_id");
        return value is not null && value.All(char.IsAsciiDigit) && Id(value) is long id
            ? id : throw new PriceMutationException("Invalid current source. Refresh this page and try again.");
    }

    private static long? Id(string? value) =>
        decimal.TryParse(value, NumberStyles.Float, Invariant, out var id)
        && id is > 0 and <= PriceQueries.MaxSafeInteger && id == decimal.Truncate(id) ? (long)id : null;

    private static decimal Quantity(string? value)
    {
        if (!decimal.TryParse(value ?? "1", NumberStyles.Float, Invariant, out var quantity)
            || quantity is < 0.0001m or > 10_000_000m)
            throw new PriceMutationException("Quantity must be between 0.0001 and 10,000,000.");
        return decimal.Round(quantity, 4, MidpointRounding.AwayFromZero);
    }

    private static decimal? Price(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!decimal.TryParse(value, NumberStyles.Float, Invariant, out var price) || price is < 0 or > 10_000_000_000m)
            throw new PriceMutationException("Invalid price.");
        return decimal.Round(price, 4, MidpointRounding.AwayFromZero);
    }

    private static string Required(IFormCollection form, string key, int max = 500) =>
        Text(form, key) is { } value && value.Length <= max ? value : throw new PriceMutationException("Required text is empty or too long.");
    private static bool HasSourceFields(IFormCollection form) =>
        Text(form, "store") is not null || Text(form, "url") is not null || Text(form, "note") is not null;
    private static string? Value(IFormCollection form, string key) => form[key].FirstOrDefault();
    private static string? Text(IFormCollection form, string key) => Trim(Value(form, key));
    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static string Now() => DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", Invariant);
    private static string Detail(string id) => $"/items/{Uri.EscapeDataString(id)}";
}
