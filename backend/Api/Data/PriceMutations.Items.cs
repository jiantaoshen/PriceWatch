namespace PriceWatch.Scheduler;

internal sealed partial class PriceMutations
{
    // A retry after a lost response must neither insert another source nor update an existing item.
    public string CreateFromChat(IFormCollection form) => db.InTransaction(() =>
    {
        if (!Guid.TryParse(Value(form, "draft_id"), out var draftId) || draftId == Guid.Empty
            || form.ContainsKey("id") || Text(form, "url") is null || Text(form, "store") is null
            || Price(Value(form, "target_price")) is not > 0)
            throw new PriceMutationException("Invalid product draft.");
        var id = draftId.ToString();
        return db.Scalar("SELECT id FROM tracked_items WHERE id=$id", ("$id", id)) is null
            ? SaveItem(form, id)
            : id;
    });

    private string SaveItem(IFormCollection form, string? newId = null)
    {
        var existingId = Value(form, "id");
        var id = string.IsNullOrEmpty(existingId) ? newId ?? Guid.NewGuid().ToString() : existingId;
        var name = Required(form, "name");
        var currency = Required(form, "currency", 3).ToUpperInvariant();
        if (currency.Length != 3 || currency.Any(letter => letter is < 'A' or > 'Z'))
            throw new PriceMutationException("Currency must be a three-letter code.");
        var unit = Text(form, "unit");
        if (unit is { Length: > 80 }) throw new PriceMutationException("Unit is too long.");
        var quantity = Quantity(Value(form, "comparison_quantity"));
        var target = Price(Value(form, "target_price"));
        var enabled = Value(form, "tracking_enabled") == "on" ? 1 : 0;
        var now = Now();
        var fields = new (string Name, object? Value)[] {
            ("$id", id), ("$name", name), ("$currency", currency), ("$unit", unit),
            ("$target", target?.ToString("F4", Invariant)), ("$quantity", quantity.ToString("F4", Invariant)),
            ("$targetUnit", (target / quantity)?.ToString("F6", Invariant)), ("$enabled", enabled), ("$now", now),
        };
        if (string.IsNullOrEmpty(existingId))
        {
            db.Execute("""
                INSERT INTO tracked_items
                  (id,item_type,name,currency,unit,target_price,comparison_quantity,target_unit_price,
                   tracking_enabled,created_at,updated_at)
                VALUES ($id,'Product',$name,$currency,$unit,$target,$quantity,$targetUnit,$enabled,$now,$now)
                """, fields);
            if (HasSourceFields(form))
                InsertSource(id, ReadSource(form, quantity.ToString("F4", Invariant), enabled), null, now);
            return id;
        }

        if (db.Execute("""
            UPDATE tracked_items SET name=$name,currency=$currency,unit=$unit,target_price=$target,
              comparison_quantity=$quantity,target_unit_price=$targetUnit,tracking_enabled=$enabled,updated_at=$now
            WHERE id=$id AND archived_at IS NULL
            """, fields) == 0) throw new PriceMutationException("Item not found.", MutationFailure.NotFound);
        if (form.ContainsKey("current_source_id"))
        {
            long? expected = Value(form, "current_source_id") == "" ? null : CurrentSourceId(form);
            SaveCurrentSource(form, id, expected, quantity.ToString("F4", Invariant), enabled, now);
        }
        return id;
    }

    private void SaveCurrentSource(IFormCollection form, string item, long? expected, string quantity, int enabled, string now)
    {
        var current = GetCurrentSource(item, expected);
        if (current is null && !HasSourceFields(form)) return;
        var source = ReadSource(form, quantity, enabled);
        if (current is not null && ((string)current["store"]!).Trim() == source.Store
            && Trim(current["url"] as string) == source.Url)
        {
            db.Execute("""
                UPDATE item_sources SET scraping_enabled=$enabled,default_quantity=$quantity,note=$note,updated_at=$now
                WHERE id=$source AND item_id=$item
                """, ("$enabled", source.Enabled), ("$quantity", source.Quantity), ("$note", source.Note),
                ("$now", now), ("$source", expected), ("$item", item));
        }
        else
            InsertSource(item, source, expected, now);
    }

    private string AddSource(IFormCollection form, long? expected)
    {
        var item = Required(form, "item_id", 40);
        var tracking = db.Row("SELECT comparison_quantity,tracking_enabled FROM tracked_items WHERE id=$item", ("$item", item))
            ?? throw new PriceMutationException("Item not found.", MutationFailure.NotFound);
        var source = ReadSource(form, (string)tracking["comparison_quantity"]!, Convert.ToInt32(tracking["tracking_enabled"], Invariant));
        GetCurrentSource(item, expected);
        InsertSource(item, source, expected, Now());
        return item;
    }

    private void InsertSource(string item, Source source, long? expected, string now)
    {
        if (expected is long old) ArchiveSource(old, item, now);
        db.Execute("""
            INSERT INTO item_sources (item_id,store,url,scraping_enabled,default_quantity,note,created_at,updated_at)
            VALUES ($item,$store,$url,$enabled,$quantity,$note,$now,$now)
            """, ("$item", item), ("$store", source.Store), ("$url", source.Url), ("$enabled", source.Enabled),
            ("$quantity", source.Quantity), ("$note", source.Note), ("$now", now));
        if (expected is not null) BestPrices.Refresh(db, item, now, "SourceChange");
    }

    private Dictionary<string, object?>? GetCurrentSource(string item, long? expected)
    {
        var sources = db.Rows("""
            SELECT id,store,url FROM item_sources WHERE item_id=$item AND archived_at IS NULL LIMIT 2
            """, ("$item", item));
        if (sources.Count > 1) throw new PriceMutationException("Archive the extra sources before changing the current source.", MutationFailure.Conflict);
        var source = sources.FirstOrDefault();
        if ((long?)source?["id"] != expected)
            throw new PriceMutationException("The current source changed. Refresh this page and try again.", MutationFailure.Conflict);
        return source;
    }

    private string ChangeSource(IFormCollection form, bool restore)
    {
        var item = Required(form, "item_id");
        var source = Id(Value(form, "source_id")) ?? throw new PriceMutationException("Invalid source.");
        var now = Now();
        if (!restore)
            ArchiveSource(source, item, now);
        else
        {
            long? expected = form.ContainsKey("current_source_id") ? CurrentSourceId(form) : null;
            if (expected == source) throw new PriceMutationException("Archived source not found.", MutationFailure.NotFound);
            GetCurrentSource(item, expected);
            if (expected is long old) ArchiveSource(old, item, now);
            if (db.Execute("""
                UPDATE item_sources SET archived_at=NULL,scraping_enabled=0,updated_at=$now
                WHERE id=$source AND item_id=$item AND archived_at IS NOT NULL
                """, ("$now", now), ("$source", source), ("$item", item)) == 0)
                throw new PriceMutationException("Archived source not found.", MutationFailure.NotFound);
            db.Execute("UPDATE tracked_items SET tracking_enabled=0 WHERE id=$item", ("$item", item));
        }
        BestPrices.Refresh(db, item, now, "SourceChange");
        return item;
    }

    private string SetArchived(string id, bool archived)
    {
        var now = Now();
        if (db.Execute("""
            UPDATE tracked_items SET archived_at=$archived,tracking_enabled=0,updated_at=$now WHERE id=$item
            """, ("$archived", archived ? now : null), ("$now", now), ("$item", id)) == 0)
            throw new PriceMutationException("Item not found.", MutationFailure.NotFound);
        return "/";
    }

    private void ArchiveSource(long source, string item, string now)
    {
        if (db.Execute("""
            UPDATE item_sources SET archived_at=$now,scraping_enabled=0,updated_at=$now WHERE id=$source AND item_id=$item
            """, ("$now", now), ("$source", source), ("$item", item)) == 0)
            throw new PriceMutationException("Source not found.", MutationFailure.NotFound);
    }

    private static Source ReadSource(IFormCollection form, string quantity, int enabled)
    {
        var store = Required(form, "store", 200);
        var url = Text(form, "url");
        if (url is not null)
        {
            if (url.Length > 2048 || url.Any(char.IsControl) || !Uri.TryCreate(url, UriKind.Absolute, out var address))
                throw new PriceMutationException("Invalid source URL.");
            if (address.Scheme is not ("http" or "https") || address.Host.Length == 0
                || address.UserInfo.Length != 0 || !address.IsDefaultPort)
                throw new PriceMutationException("Source URLs must use public HTTP(S) without credentials or custom ports.");
        }
        var note = Text(form, "note");
        if (note is { Length: > 2000 }) throw new PriceMutationException("Source note is too long.");
        return new(store, url, url is null ? 0 : enabled, quantity, note);
    }
}
