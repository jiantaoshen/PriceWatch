using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace PriceWatch.Scheduler.Tests;

public class BackendDataTests
{
    [Fact]
    public void ItemChartIncludesAllEligibleBestPricesInTimeOrder()
    {
        using var fixture = new TestDatabase();
        for (var index = 0; index < 83; index++)
        {
            var run = $"chart-{index}";
            fixture.RegisterRun(run);
            fixture.Save(100 + index, run, DateTimeOffset.UnixEpoch.AddDays(index).ToString("O"));
        }
        fixture.Db.Execute("UPDATE scrape_results SET review_status='Rejected',reviewed_at='now' WHERE run_id='chart-1'");

        var history = new PriceQueries(fixture.Db).Item("item1")!.BestHistory;
        Assert.Equal(82, history.Count);
        Assert.Equal("100.0000", history[0]["price"]);
        Assert.Equal("102.0000", history[1]["price"]);
        Assert.Equal("182.0000", history[^1]["price"]);
    }

    [Fact]
    public void ChatRetryCreatesOneTrackedItemAndSourceAndCannotOverwriteAnItem()
    {
        using var fixture = new TestDatabase();
        var mutations = new PriceMutations(fixture.Db);
        var id = Guid.NewGuid().ToString();
        var fields = new Dictionary<string, StringValues>
        {
            ["draft_id"] = id, ["name"] = "Notebook", ["currency"] = "SEK",
            ["target_price"] = "20",
            ["store"] = "example", ["url"] = "https://example.se/product?variant=1",
        };
        Assert.Equal(id, Assert.IsType<MutationSucceeded>(mutations.CreateFromChat(new FormCollection(fields)).Value).ItemId);
        fields["name"] = "Changed";
        Assert.Equal(id, Assert.IsType<MutationSucceeded>(mutations.CreateFromChat(new FormCollection(fields)).Value).ItemId);
        var details = new PriceQueries(fixture.Db).Item(id)!;
        Assert.Equal("Notebook", details.Item["name"]);
        Assert.Equal("20.0000", details.Item["target_price"]);
        Assert.Null(details.Item["archived_at"]);
        Assert.DoesNotContain("tracking_enabled", details.Item.Keys);
        var source = Assert.Single(details.Sources);
        Assert.Equal("example", source["store"]);
        Assert.Equal("https://example.se/product?variant=1", source["url"]);
        fields["id"] = "item1";
        Assert.IsType<InvalidMutation>(mutations.CreateFromChat(new FormCollection(fields)).Value);
    }

    [Fact]
    public void RejectedChatSourceRollsBackNewItemAndAllowsCorrectedRetry()
    {
        using var fixture = new TestDatabase();
        var db = fixture.Db;
        var mutations = new PriceMutations(db);
        var id = Guid.NewGuid().ToString();
        var fields = new Dictionary<string, StringValues>
        {
            ["draft_id"] = id, ["name"] = "Notebook", ["currency"] = "SEK", ["target_price"] = "20",
            ["store"] = "Shop", ["url"] = "invalid",
        };

        var result = mutations.CreateFromChat(new FormCollection(fields));
        Assert.Equal("Invalid source URL.", Assert.IsType<InvalidMutation>(result.Value).Message);
        Assert.Null(db.Scalar("SELECT id FROM tracked_items WHERE id=$id", ("$id", id)));

        fields["url"] = "https://example.com/product";
        var saved = mutations.CreateFromChat(new FormCollection(fields));
        Assert.Equal(id, Assert.IsType<MutationSucceeded>(saved.Value).ItemId);
        Assert.Equal(1L, db.Scalar("SELECT COUNT(*) FROM item_sources WHERE item_id=$id", ("$id", id)));
    }

    [Fact]
    public void EditingTheSameSourceKeepsItsIdAndClearsAnOptionalTarget()
    {
        using var fixture = new TestDatabase();
        var db = fixture.Db;
        db.Execute("UPDATE tracked_items SET target_price='15'");
        var saved = new PriceMutations(db).Apply("save-item", new FormCollection(new()
        {
            ["id"] = "item1", ["name"] = "Edited", ["currency"] = "SEK", ["target_price"] = "",
            ["current_source_id"] = "1", ["store"] = "Test Shop", ["url"] = "https://example.com",
            ["note"] = "Updated",
        }));
        Assert.Equal("/items/item1", Assert.IsType<MutationSucceeded>(saved.Value).Redirect);
        var item = new PriceQueries(db).Item("item1")!;
        Assert.Null(item.Item["target_price"]);
        Assert.DoesNotContain("comparison_quantity", item.Item.Keys);
        Assert.DoesNotContain("unit", item.Item.Keys);
        var source = Assert.Single(item.Sources);
        Assert.Equal(1L, source["id"]);
        Assert.Equal("Updated", source["note"]);
        Assert.DoesNotContain("default_quantity", source.Keys);
        Assert.Empty(item.ArchivedSources);
    }

    [Fact]
    public void MissingRestoreTargetRollsBackArchivingTheCurrentSource()
    {
        using var fixture = new TestDatabase();
        var result = new PriceMutations(fixture.Db).Apply("restore-source", new FormCollection(new()
        {
            ["item_id"] = "item1", ["source_id"] = "999", ["current_source_id"] = "1",
        }));

        Assert.IsType<MutationNotFound>(result.Value);
        Assert.Equal(1L, fixture.Db.Scalar("SELECT id FROM item_sources WHERE archived_at IS NULL"));
    }

    [Fact]
    public void DatabaseFailureDuringSourceInsertRollsBackAndPropagates()
    {
        using var fixture = new TestDatabase();
        var db = fixture.Db;
        db.Execute("""
            CREATE TRIGGER reject_source BEFORE INSERT ON item_sources
            BEGIN SELECT RAISE(ABORT, 'source insert failed'); END;
            """);
        var form = new FormCollection(new()
        {
            ["item_id"] = "item1", ["current_source_id"] = "1", ["store"] = "Replacement",
        });
        var mutations = new PriceMutations(db);
        Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(() => mutations.Apply("replace-source", form));
        Assert.Equal(1L, db.Scalar("SELECT id FROM item_sources WHERE archived_at IS NULL"));
    }

    [Fact]
    public void DeleteArchivedProductRemovesItsEntireHistoryAndPreservesOtherProductsInTheSameRun()
    {
        using var fixture = new TestDatabase();
        var db = fixture.Db;
        fixture.SetBaseline();
        fixture.Save(119);
        db.Execute("""
            UPDATE tracked_items SET archived_at='now' WHERE id='item1';
            UPDATE item_sources SET archived_at='now' WHERE id=1;
            INSERT INTO tracked_items(id,item_type,name,currency,created_at,updated_at)
            VALUES ('other','Product','Other','SEK','now','now');
            INSERT INTO item_sources(id,item_id,store,created_at,updated_at)
            VALUES (2,'other','Other Shop','now','now'),(3,'item1','New Shop','now','now');
            UPDATE scrape_runs SET total_items=2,successful=2,status='Success' WHERE id='run1';
            """);
        var other = fixture.Job with { ItemId = "other", SourceId = 2 };
        db.InTransaction(() => new PriceStore(db).Save("run1", other, new("other", 2, true, 110, null, TestDatabase.Observed)));
        db.Execute("""
            INSERT INTO price_alert_events(item_id,best_price_state_id,price,target_price,status,created_at)
            SELECT item_id,id,price,'120','Sent','now' FROM best_price_states
            """);
        Assert.Equal(2L, db.Scalar("SELECT COUNT(*) FROM price_alert_events"));

        var form = new FormCollection(new() { ["id"] = "item1" });
        var mutations = new PriceMutations(db);
        var deleted = Assert.IsType<MutationSucceeded>(mutations.Apply("delete-item", form).Value);
        Assert.Equal("/product", deleted.Redirect);
        Assert.IsType<MutationNotFound>(mutations.Apply("delete-item", form).Value);
        Assert.Equal("other", Assert.Single(db.Rows("SELECT id FROM tracked_items"))["id"]);
        Assert.Equal("other", Assert.Single(db.Rows("SELECT item_id FROM item_sources"))["item_id"]);
        Assert.Equal("other", Assert.Single(db.Rows("SELECT item_id FROM price_history"))["item_id"]);
        Assert.Equal("other", Assert.Single(db.Rows("SELECT item_id FROM scrape_results"))["item_id"]);
        Assert.Equal("other", Assert.Single(db.Rows("SELECT item_id FROM best_price_states"))["item_id"]);
        Assert.Equal("other", Assert.Single(db.Rows("SELECT item_id FROM best_price_state_sources"))["item_id"]);
        Assert.Equal("other", Assert.Single(db.Rows("SELECT item_id FROM price_alert_events"))["item_id"]);
        Assert.Equal(2L, db.Scalar("SELECT successful FROM scrape_runs WHERE id='run1'"));
        Assert.Empty(db.Rows("PRAGMA foreign_key_check"));
    }

    [Fact]
    public void FailedProductDeletionRollsBackDependentDeletes()
    {
        using var fixture = new TestDatabase();
        fixture.Save(119);
        var db = fixture.Db;
        db.Execute("""
            CREATE TRIGGER reject_delete BEFORE DELETE ON tracked_items
            BEGIN SELECT RAISE(ABORT, 'delete failed'); END;
            """);
        var form = new FormCollection(new() { ["id"] = "item1" });
        Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(() => new PriceMutations(db).Apply("delete-item", form));
        var product = new PriceQueries(db).Item("item1")!;
        Assert.Single(product.Sources);
        Assert.Single(product.BestHistory);
        Assert.Single(db.Rows("SELECT p.id FROM price_history p JOIN scrape_results r ON r.id=p.scrape_result_id"));
    }

    [Fact]
    public void ProductAndSourceWritesKeepHistoryAndRollBackAStaleEdit()
    {
        using var fixture = new TestDatabase();
        var db = fixture.Db;
        var mutations = new PriceMutations(db);
        var queries = new PriceQueries(db);

        var redirect = Apply("save-item", ("name", "Åpples"), ("currency", "sek"),
            ("target_price", "30"), ("store", "First Shop"), ("url", "https://example.com/product"));
        Assert.StartsWith("/items/", redirect);
        var item = redirect["/items/".Length..];
        var source = queries.Item(item)!.Sources.Single()["id"]!.ToString()!;
        Assert.Equal(redirect, Apply("add-price", ("item_id", item), ("source_id", source), ("price", "24")));
        var product = Assert.Single(queries.Products("below", "ÅP", "price", null).Items);
        Assert.True(product.BelowTarget);
        Assert.DoesNotContain("tracking_enabled", product.Item.Keys);
        Assert.Equal("24.0000", product.Item["current_price"]);
        Assert.Equal("Manual", Assert.Single(queries.ItemHistory(item, null)!.Items)["origin"]);

        var stale = mutations.Apply("save-item", new FormCollection(new()
        {
            ["id"] = item, ["name"] = "Stale edit", ["currency"] = "SEK",
            ["current_source_id"] = "999", ["store"] = "Other Shop",
        }));
        Assert.IsType<MutationConflict>(stale.Value);
        Assert.Equal("Åpples", queries.Item(item)!.Item["name"]);

        Apply("replace-source", ("item_id", item), ("current_source_id", source), ("store", "Second Shop"),
            ("url", "https://example.org/product"));
        var newSource = queries.Item(item)!.Sources.Single()["id"]!.ToString()!;
        Assert.Equal(source, queries.Item(item)!.ArchivedSources.Single()["id"]!.ToString());
        Assert.Null(queries.Item(item)!.Item["current_price"]);

        Apply("restore-source", ("item_id", item), ("source_id", source), ("current_source_id", newSource));
        var restored = queries.Item(item)!;
        Assert.Equal("24.0000", restored.Item["current_price"]);
        Assert.Null(restored.Item["archived_at"]);
        Assert.Null(Assert.Single(restored.Sources)["archived_at"]);
        Assert.DoesNotContain("scraping_enabled", restored.Sources[0].Keys);
        Assert.DoesNotContain("scraping_enabled", Assert.Single(restored.ArchivedSources).Keys);
        Assert.Single(queries.ItemHistory(item, null)!.Items);

        string Apply(string operation, params (string Key, string Value)[] input)
        {
            var form = new FormCollection(input.ToDictionary(field => field.Key, field => new StringValues(field.Value)));
            return Assert.IsType<MutationSucceeded>(mutations.Apply(operation, form).Value).Redirect;
        }
    }

    [Fact]
    public void ExclusionRetainsAuditHistoryAndRunContract()
    {
        using var fixture = new TestDatabase();
        fixture.SetBaseline();
        Assert.Equal("Suspicious", fixture.Save(10));
        var queries = new PriceQueries(fixture.Db);
        var history = queries.ItemHistory("item1", null)!;
        var price = history.Items[0]["id"]!.ToString()!;
        var form = new FormCollection(new()
        {
            ["item_id"] = "item1",
            ["price_id"] = price,
            ["page"] = "2",
        });

        var mutations = new PriceMutations(fixture.Db);
        var excluded = Assert.IsType<MutationSucceeded>(mutations.Apply("exclude-price", form).Value);
        Assert.Equal("/items/item1?page=2", excluded.Redirect);
        Assert.IsType<MutationConflict>(mutations.Apply("exclude-price", form).Value);
        Assert.Equal("100.0000", queries.Item("item1")!.Item["current_price"]);
        Assert.Equal(2, queries.ItemHistory("item1", null)!.Items.Count);
        Assert.Equal(1L, queries.ItemHistory("item1", null)!.Items[0]["excluded"]);
        Assert.Null(queries.Item("item1")!.Item["previous_price"]);
        Assert.Empty(queries.Alerts(null).Items);

        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        using var unselected = JsonDocument.Parse(JsonSerializer.Serialize(queries.Runs(null, null, null), options));
        Assert.False(unselected.RootElement.TryGetProperty("results", out _));
        using var selected = JsonDocument.Parse(JsonSerializer.Serialize(queries.Runs("run1", null, null), options));
        Assert.Equal("run1", selected.RootElement.GetProperty("selectedId").GetString());
        Assert.Equal("Suspicious", selected.RootElement.GetProperty("results").GetProperty("items")[0]
            .GetProperty("result_status").GetString());
    }
}
