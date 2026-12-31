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

    private MutationResult Mutate(Func<MutationResult> work) =>
        db.InTransaction(work, static result => result is MutationSucceeded);

    public MutationResult Apply(string operation, IFormCollection form, bool fromChat = false) => Mutate(() => (operation, fromChat) switch
    {
        ("save-item", true) when form.ContainsKey("draft_id") => CreateFromDraft(form),
        ("save-item" or "delete-item", true) => ApplyConfirmedSelection(operation, form),
        ("save-item", false) => SaveItem(form),
        ("delete-item", false) => DeleteItem(form),
        ("archive-item", false) => SetArchived(form, true),
        ("restore-item", false) => SetArchived(form, false),
        _ => new MutationNotFound("Unknown operation."),
    });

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
    private static string? Value(IFormCollection form, string key) => form[key].FirstOrDefault();
    private static string? Text(IFormCollection form, string key) => Trim(Value(form, key));
    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static string Now() => DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", Invariant);

    private static MutationSucceeded Detail(string id) => new(id, $"/items/{Uri.EscapeDataString(id)}");
}
