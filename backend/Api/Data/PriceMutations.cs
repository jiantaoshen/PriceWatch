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
    private static readonly InvalidMutation InvalidPrice = new("Invalid price.");
    private static readonly InvalidMutation InvalidCurrentSource = new("Invalid current source. Refresh this page and try again.");
    private sealed record Source(string Store, string? Url, string? Note);

    private MutationResult Mutate(Func<MutationResult> work) =>
        db.InTransaction(work, static result => result is MutationSucceeded);

    public MutationResult Apply(string operation, IFormCollection form) => Mutate(() => operation switch
    {
        "save-item" => SaveItem(form),
        "delete-item" => DeleteItem(form),
        "archive-item" => SetArchived(form, true),
        "restore-item" => SetArchived(form, false),
        "add-source" => AddSource(form, null),
        "replace-source" => CurrentSourceId(form) is long id ? AddSource(form, id) : InvalidCurrentSource,
        "archive-source" => ChangeSource(form, false),
        "restore-source" => ChangeSource(form, true),
        _ => new MutationNotFound("Unknown operation."),
    });

    private static long? CurrentSourceId(IFormCollection form)
    {
        var value = Value(form, "current_source_id");
        return value is not null && value.All(char.IsAsciiDigit) ? Id(value) : null;
    }

    private static long? Id(string? value) =>
        decimal.TryParse(value, NumberStyles.Float, Invariant, out var id)
        && id is > 0 and <= PriceQueries.MaxSafeInteger && id == decimal.Truncate(id) ? (long)id : null;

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

    private static MutationSucceeded Detail(string id) => new(id, $"/items/{Uri.EscapeDataString(id)}");
}
