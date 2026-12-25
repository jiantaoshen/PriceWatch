using System.Globalization;

namespace PriceWatch.Scheduler;

internal union MutationResult(MutationSucceeded, InvalidMutation, MutationNotFound, MutationConflict);
internal sealed record MutationSucceeded(string ItemId, string Redirect);
internal sealed record InvalidMutation(string Message);
internal sealed record MutationNotFound(string Message);
internal sealed record MutationConflict(string Message);

internal sealed partial class PriceMutations(SqliteStore db)
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly InvalidMutation InvalidText = new("Required text is empty or too long.");
    private static readonly InvalidMutation InvalidQuantity = new("Quantity must be between 0.0001 and 10,000,000.");
    private static readonly InvalidMutation InvalidPrice = new("Invalid price.");
    private static readonly InvalidMutation InvalidCurrentSource = new("Invalid current source. Refresh this page and try again.");
    private sealed record Source(string Store, string? Url, int Enabled, string Quantity, string? Note);

    private MutationResult Mutate(Func<MutationResult> work) =>
        db.InTransaction(work, static result => result is MutationSucceeded);

    public MutationResult Apply(string operation, IFormCollection form) => Mutate(() => operation switch
    {
        "save-item" => SaveItem(form),
        "archive-item" => SetArchived(form, true),
        "restore-item" => SetArchived(form, false),
        "add-source" => AddSource(form, null),
        "replace-source" => CurrentSourceId(form) is long id ? AddSource(form, id) : InvalidCurrentSource,
        "add-price" => AddManualPrice(form),
        "archive-source" => ChangeSource(form, false),
        "restore-source" => ChangeSource(form, true),
        "exclude-price" => ExcludePrice(form),
        _ => new MutationNotFound("Unknown operation."),
    });

    private MutationResult AddManualPrice(IFormCollection form)
    {
        var item = Value(form, "item_id");
        var source = Id(Value(form, "source_id"));
        if (!TryPrice(Value(form, "price"), out var price)) return InvalidPrice;
        if (Quantity(Value(form, "quantity")) is not decimal quantity) return InvalidQuantity;
        if (string.IsNullOrEmpty(item) || source is null || price is null)
            return new InvalidMutation("Invalid price entry.");
        var itemParameter = ("$item", item);
        var sourceParameter = ("$source", source.Value);
        if (db.Scalar("SELECT id FROM item_sources WHERE id=$source AND item_id=$item AND archived_at IS NULL",
            sourceParameter, itemParameter) is null)
            return new InvalidMutation("Source does not belong to this item.");
        var now = Now();
        db.Execute("""
            INSERT INTO price_history (item_id,source_id,price,quantity,unit_price,origin,recorded_at)
            VALUES ($item,$source,$price,$quantity,$unit,'Manual',$now)
            """, itemParameter, sourceParameter, ("$price", price.Value.ToString("F4", Invariant)),
            ("$quantity", quantity.ToString("F4", Invariant)), ("$unit", (price.Value / quantity).ToString("F6", Invariant)),
            ("$now", now));
        BestPrices.Refresh(db, item, now, "Manual");
        return Detail(item);
    }

    private MutationResult ExcludePrice(IFormCollection form)
    {
        if (Required(form, "item_id") is not { } item) return InvalidText;
        if (Id(Value(form, "price_id")) is not long price) return new InvalidMutation("Invalid price history entry.");
        var parameter = ("$item", item);
        var result = db.Scalar("""
            SELECT p.scrape_result_id FROM price_history p
            JOIN scrape_results r ON r.id=p.scrape_result_id
            WHERE p.id=$price AND p.item_id=$item AND r.result_status='Suspicious'
            """, ("$price", price), parameter);
        if (result is null) return new MutationNotFound("Active suspicious price not found.");
        var now = Now();
        if (db.Execute("""
            UPDATE scrape_results SET review_status='Rejected',reviewed_at=$now
            WHERE id=$id AND review_status!='Rejected'
            """, ("$now", now), ("$id", result)) == 0)
            return new MutationConflict("Price was already excluded.");
        BestPrices.Refresh(db, item, now, "PriceExcluded");
        db.Execute("""
            UPDATE tracked_items SET previous_price=NULL,previous_quantity=NULL,previous_unit_price=NULL,
              last_price_changed_at=NULL,last_successful_price_at=(
                SELECT MAX(p.recorded_at) FROM price_history p JOIN item_sources s ON s.id=p.source_id
                LEFT JOIN scrape_results r ON r.id=p.scrape_result_id
                WHERE p.item_id=$item AND s.archived_at IS NULL AND COALESCE(r.review_status,'')!='Rejected'
              ),updated_at=$now WHERE id=$item
            """, parameter, ("$now", now));
        return Detail(item, PriceQueries.ReadPage(Value(form, "page")));
    }

    private static long? CurrentSourceId(IFormCollection form)
    {
        var value = Value(form, "current_source_id");
        return value is not null && value.All(char.IsAsciiDigit) ? Id(value) : null;
    }

    private static long? Id(string? value) =>
        decimal.TryParse(value, NumberStyles.Float, Invariant, out var id)
        && id is > 0 and <= PriceQueries.MaxSafeInteger && id == decimal.Truncate(id) ? (long)id : null;

    private static decimal? Quantity(string? value)
    {
        if (!decimal.TryParse(value ?? "1", NumberStyles.Float, Invariant, out var quantity)
            || quantity is < 0.0001m or > 10_000_000m)
            return null;
        return decimal.Round(quantity, 4, MidpointRounding.AwayFromZero);
    }

    private static bool TryPrice(string? value, out decimal? amount)
    {
        amount = null;
        if (string.IsNullOrWhiteSpace(value)) return true;
        if (!decimal.TryParse(value, NumberStyles.Float, Invariant, out var price) || price is < 0 or > 10_000_000_000m)
            return false;
        amount = decimal.Round(price, 4, MidpointRounding.AwayFromZero);
        return true;
    }

    private static string? Required(IFormCollection form, string key, int max = 500) =>
        Text(form, key) is { } value && value.Length <= max ? value : null;
    private static bool HasSourceFields(IFormCollection form) =>
        Text(form, "store") is not null || Text(form, "url") is not null || Text(form, "note") is not null;
    private static string? Value(IFormCollection form, string key) => form[key].FirstOrDefault();
    private static string? Text(IFormCollection form, string key) => Trim(Value(form, key));
    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static string Now() => DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", Invariant);

    private static MutationSucceeded Detail(string id, long page = 1)
    {
        var path = $"/items/{Uri.EscapeDataString(id)}";
        return new(id, page > 1 ? $"{path}?page={page}" : path);
    }
}
