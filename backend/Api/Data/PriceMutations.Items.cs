using System.Globalization;

namespace PriceWatch.Scheduler;

internal sealed partial class PriceMutations
{
    private MutationResult ApplyConfirmedSelection(string operation, IFormCollection form)
    {
        if (form["id"].Count != 1 || Required(form, "id") is not { } id || id != Value(form, "id")
            || Required(form, "version") is not { } version || form.ContainsKey("note"))
            return new InvalidMutation("Invalid product selection.");

        // Check the preview and write under the same SQLite transaction.
        var current = new PriceQueries(db).ChatVersion(id);
        if (current is null) return new MutationNotFound("Item not found.");
        if (current != version) return new MutationConflict("The product changed. Select it again.");
        return operation switch
        {
            "save-item" when form.ContainsKey("target_price") && form.ContainsKey("listing_revision") => SaveItem(form),
            "delete-item" => DeleteItem(form),
            _ => new InvalidMutation("Invalid product command."),
        };
    }

    // A retry after a lost response must never overwrite a product that was already saved.
    private MutationResult CreateFromDraft(IFormCollection form)
    {
        if (!Guid.TryParse(Value(form, "draft_id"), out var draftId) || draftId == Guid.Empty
            || form.ContainsKey("id") || Text(form, "url") is null || Text(form, "store") is null)
            return new InvalidMutation("Invalid product draft.");
        if (!TryPrice(Value(form, "target_price"), out var price)) return InvalidPrice;
        if (price is not > 0) return new InvalidMutation("Invalid product draft.");
        var id = draftId.ToString();
        return db.Scalar("SELECT id FROM tracked_items WHERE id=$id", ("$id", id)) is null
            ? SaveItem(form, id)
            : Detail(id);
    }

    private MutationResult SaveItem(IFormCollection form, string? newId = null)
    {
        var existingId = Value(form, "id");
        var id = string.IsNullOrEmpty(existingId) ? newId ?? Guid.NewGuid().ToString() : existingId;
        if (Required(form, "name") is not { } name || Required(form, "currency", 3) is not { } code)
            return InvalidText;
        var currency = code.ToUpperInvariant();
        if (currency.Length != 3 || currency.Any(letter => letter is < 'A' or > 'Z'))
            return new InvalidMutation("Currency must be a three-letter code.");
        if (!TryPrice(Value(form, "target_price"), out var target)) return InvalidPrice;
        var store = Text(form, "store");
        var url = Text(form, "url");
        var note = Text(form, "note");
        long revision = 0;
        var changed = false;
        if (!string.IsNullOrEmpty(existingId))
        {
            var current = db.Row("""
                SELECT store,url,note,listing_revision FROM tracked_items WHERE id=$id AND archived_at IS NULL
                """, ("$id", id));
            if (current is null) return new MutationNotFound("Item not found.");
            revision = (long)current["listing_revision"]!;
            if (form.ContainsKey("listing_revision") || form.ContainsKey("store")
                || form.ContainsKey("url") || form.ContainsKey("note"))
            {
                if (!long.TryParse(Value(form, "listing_revision"), NumberStyles.None, Invariant, out var expected))
                    return new InvalidMutation("Invalid listing revision. Refresh this page and try again.");
                if (expected != revision)
                    return new MutationConflict("The store or URL changed. Refresh this page and try again.");
            }
            if (!form.ContainsKey("store")) store = current["store"] as string;
            if (!form.ContainsKey("url")) url = current["url"] as string;
            if (!form.ContainsKey("note")) note = current["note"] as string;
            changed = store != (string?)current["store"] || url != (string?)current["url"];
            if (changed) revision++;
        }

        if (store is { Length: > 200 } || (store is null && (url is not null || note is not null)))
            return new InvalidMutation("Enter a store name of up to 200 characters.");
        if (url is not null)
        {
            if (url.Length > 2048 || url.Any(char.IsControl) || !Uri.TryCreate(url, UriKind.Absolute, out var address))
                return new InvalidMutation("Invalid product URL.");
            if (address.Scheme is not ("http" or "https") || address.Host.Length == 0
                || address.UserInfo.Length != 0 || !address.IsDefaultPort)
                return new InvalidMutation("Product URLs must use public HTTP(S) without credentials or custom ports.");
        }
        if (note is { Length: > 2000 }) return new InvalidMutation("Note is too long.");

        var fields = new (string Name, object? Value)[] {
            ("$id", id), ("$name", name), ("$currency", currency),
            ("$target", target?.ToString("F4", Invariant)), ("$now", Now()),
            ("$store", store), ("$url", url), ("$note", note),
        };
        if (string.IsNullOrEmpty(existingId))
        {
            db.Execute("""
                INSERT INTO tracked_items
                  (id,item_type,name,currency,target_price,store,url,note,created_at,updated_at)
                VALUES ($id,'Product',$name,$currency,$target,$store,$url,$note,$now,$now)
                """, fields);
        }
        else
        {
            db.Execute("""
                UPDATE tracked_items SET name=$name,currency=$currency,target_price=$target,updated_at=$now,
                  store=$store,url=$url,note=$note,listing_revision=$revision,
                  current_price=CASE WHEN $changed THEN NULL ELSE current_price END
                WHERE id=$id
                """, [.. fields, ("$revision", revision), ("$changed", changed)]);
        }
        return Detail(id);
    }

    private MutationResult DeleteItem(IFormCollection form)
    {
        if (form["id"].Count != 1 || Required(form, "id") is not { } id || id != Value(form, "id"))
            return new InvalidMutation("Invalid item ID.");

        var item = ("$item", id);
        // Runs are shared. Delete only this item's records, children first, inside Mutate's transaction.
        db.Execute("""
            DELETE FROM price_alert_events WHERE item_id=$item;
            DELETE FROM best_price_states WHERE item_id=$item;
            DELETE FROM price_history WHERE item_id=$item;
            DELETE FROM scrape_results WHERE item_id=$item;
            """, item);
        if (db.Execute("DELETE FROM tracked_items WHERE id=$item", item) == 0)
            return new MutationNotFound("Item not found.");
        return new MutationSucceeded(id, "/product");
    }

    private MutationResult SetArchived(IFormCollection form, bool archived)
    {
        if (Required(form, "id") is not { } id) return InvalidText;
        var now = Now();
        if (db.Execute("""
            UPDATE tracked_items SET archived_at=$archived,updated_at=$now WHERE id=$item
            """, ("$archived", archived ? now : null), ("$now", now), ("$item", id)) == 0)
            return new MutationNotFound("Item not found.");
        return new MutationSucceeded(id, "/product");
    }
}
