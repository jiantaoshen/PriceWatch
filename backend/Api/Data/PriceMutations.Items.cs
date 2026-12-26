namespace PriceWatch.Scheduler;

internal sealed partial class PriceMutations
{
    // A retry after a lost response must neither insert another source nor update an existing item.
    public MutationResult CreateFromChat(IFormCollection form) => Mutate(() =>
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
    });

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
        var now = Now();
        var fields = new (string Name, object? Value)[] {
            ("$id", id), ("$name", name), ("$currency", currency),
            ("$target", target?.ToString("F4", Invariant)),
            ("$now", now),
        };
        if (string.IsNullOrEmpty(existingId))
        {
            db.Execute("""
                INSERT INTO tracked_items
                  (id,item_type,name,currency,target_price,created_at,updated_at)
                VALUES ($id,'Product',$name,$currency,$target,$now,$now)
                """, fields);
            if (!HasSourceFields(form)) return Detail(id);
            return ReadSource(form) switch
            {
                InvalidMutation invalid => invalid,
                Source source => InsertSource(id, source, null, now),
            };
        }

        if (db.Execute("""
            UPDATE tracked_items SET name=$name,currency=$currency,target_price=$target,updated_at=$now
            WHERE id=$id AND archived_at IS NULL
            """, fields) == 0) return new MutationNotFound("Item not found.");
        if (!form.ContainsKey("current_source_id")) return Detail(id);

        var expected = CurrentSourceId(form);
        if (expected is null && Value(form, "current_source_id") != "") return InvalidCurrentSource;
        if (CheckCurrentSource(id, expected, out var current) is { } conflict) return conflict;
        if (current is null && !HasSourceFields(form)) return Detail(id);
        return ReadSource(form) switch
        {
            InvalidMutation invalid => invalid,
            Source source when expected is long sourceId && current is not null
                && ((string)current["store"]!).Trim() == source.Store && Trim(current["url"] as string) == source.Url
                => UpdateSource(id, source, sourceId, now),
            Source source => InsertSource(id, source, expected, now),
        };
    }

    private MutationResult UpdateSource(string item, Source source, long sourceId, string now)
    {
        db.Execute("""
            UPDATE item_sources SET note=$note,updated_at=$now
            WHERE id=$source AND item_id=$item
            """, ("$note", source.Note), ("$now", now), ("$source", sourceId), ("$item", item));
        return Detail(item);
    }

    private MutationResult AddSource(IFormCollection form, long? expected)
    {
        if (Required(form, "item_id", 40) is not { } item) return InvalidText;
        if (db.Scalar("SELECT 1 FROM tracked_items WHERE id=$item", ("$item", item)) is null)
            return new MutationNotFound("Item not found.");
        return ReadSource(form) switch
        {
            InvalidMutation invalid => invalid,
            Source when CheckCurrentSource(item, expected, out _) is { } conflict => conflict,
            Source source => InsertSource(item, source, expected, Now()),
        };
    }

    private MutationResult InsertSource(string item, Source source, long? expected, string now)
    {
        if (expected is long old && !TryArchiveSource(old, item, now)) return new MutationNotFound("Source not found.");
        db.Execute("""
            INSERT INTO item_sources (item_id,store,url,note,created_at,updated_at)
            VALUES ($item,$store,$url,$note,$now,$now)
            """, ("$item", item), ("$store", source.Store), ("$url", source.Url),
            ("$note", source.Note), ("$now", now));
        if (expected is not null) BestPrices.Refresh(db, item, now, "SourceChange");
        return Detail(item);
    }

    private MutationConflict? CheckCurrentSource(string item, long? expected, out Dictionary<string, object?>? current)
    {
        var sources = db.Rows("""
            SELECT id,store,url FROM item_sources WHERE item_id=$item AND archived_at IS NULL LIMIT 2
            """, ("$item", item));
        current = sources.FirstOrDefault();
        if (sources.Count > 1) return new MutationConflict("Archive the extra sources before changing the current source.");
        return (long?)current?["id"] != expected
            ? new MutationConflict("The current source changed. Refresh this page and try again.")
            : null;
    }

    private MutationResult ChangeSource(IFormCollection form, bool restore)
    {
        if (Required(form, "item_id") is not { } item) return InvalidText;
        if (Id(Value(form, "source_id")) is not long source) return new InvalidMutation("Invalid source.");
        var now = Now();
        if (!restore)
        {
            if (!TryArchiveSource(source, item, now)) return new MutationNotFound("Source not found.");
        }
        else
        {
            var expected = CurrentSourceId(form);
            if (form.ContainsKey("current_source_id") && expected is null) return InvalidCurrentSource;
            if (expected == source) return new MutationNotFound("Archived source not found.");
            if (CheckCurrentSource(item, expected, out _) is { } conflict) return conflict;
            if (expected is long old && !TryArchiveSource(old, item, now)) return new MutationNotFound("Source not found.");
            if (db.Execute("""
                UPDATE item_sources SET archived_at=NULL,updated_at=$now
                WHERE id=$source AND item_id=$item AND archived_at IS NOT NULL
                """, ("$now", now), ("$source", source), ("$item", item)) == 0)
                return new MutationNotFound("Archived source not found.");
        }
        BestPrices.Refresh(db, item, now, "SourceChange");
        return Detail(item);
    }

    private MutationResult DeleteItem(IFormCollection form)
    {
        if (form["id"].Count != 1 || Required(form, "id") is not { } id || id != Value(form, "id"))
            return new InvalidMutation("Invalid item ID.");

        var item = ("$item", id);
        // Runs are shared. Delete only this item's records, children first, inside Mutate's transaction.
        db.Execute("""
            DELETE FROM price_alert_events WHERE item_id=$item;
            DELETE FROM best_price_state_sources WHERE item_id=$item;
            DELETE FROM best_price_states WHERE item_id=$item;
            DELETE FROM price_history WHERE item_id=$item;
            DELETE FROM scrape_results WHERE item_id=$item;
            DELETE FROM item_sources WHERE item_id=$item;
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

    private bool TryArchiveSource(long source, string item, string now) => db.Execute("""
        UPDATE item_sources SET archived_at=$now,updated_at=$now WHERE id=$source AND item_id=$item
        """, ("$now", now), ("$source", source), ("$item", item)) != 0;

    private union SourceResult(Source, InvalidMutation);

    private static SourceResult ReadSource(IFormCollection form)
    {
        if (Required(form, "store", 200) is not { } store) return InvalidText;
        var url = Text(form, "url");
        if (url is not null)
        {
            if (url.Length > 2048 || url.Any(char.IsControl) || !Uri.TryCreate(url, UriKind.Absolute, out var address))
                return new InvalidMutation("Invalid source URL.");
            if (address.Scheme is not ("http" or "https") || address.Host.Length == 0
                || address.UserInfo.Length != 0 || !address.IsDefaultPort)
                return new InvalidMutation("Source URLs must use public HTTP(S) without credentials or custom ports.");
        }
        var note = Text(form, "note");
        if (note is { Length: > 2000 }) return new InvalidMutation("Source note is too long.");
        return new Source(store, url, note);
    }
}
