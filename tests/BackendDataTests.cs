using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace PriceWatch.Scheduler.Tests;

public class BackendDataTests
{
    [Fact]
    public void ChatCommandsSearchByTermsAndRejectStaleSelectionsBeforeWriting()
    {
        using var fixture = new TestDatabase();
        var db = fixture.Db;
        db.Execute("""
            UPDATE tracked_items SET name='Hiking shoes',store='Stadium',note='Keep me',target_price='100';
            INSERT INTO tracked_items(id,item_type,name,currency,archived_at,created_at,updated_at)
            VALUES ('old','Product','Running shoes','SEK','now','now','now');
            """);
        var query = new PriceQueries(db);
        Assert.Empty(query.ChatProducts("missing", true, null).Items);
        Assert.Single(query.ChatProducts("shoes", false, null).Items);
        Assert.Equal(2, query.ChatProducts("shoes", true, null).Items.Count);
        Assert.Equal("old", Assert.Single(query.ChatProducts("shoes", true, null, archivedOnly: true).Items)["id"]);
        var candidate = Assert.Single(query.ChatProducts("stad SHOE", false, null).Items);
        Assert.Equal("item1", candidate["id"]);
        var fields = new Dictionary<string, StringValues>
        {
            ["id"] = "item1", ["version"] = (string)candidate["version"]!, ["listing_revision"] = "0",
            ["name"] = "Boots", ["currency"] = "EUR", ["target_price"] = "65",
            ["store"] = "new", ["url"] = "https://new.example/boots",
        };
        var mutations = new PriceMutations(db);
        var form = new FormCollection(fields);
        db.Execute("UPDATE tracked_items SET current_price='75.0000' WHERE id='item1'");
        var priced = Assert.Single(query.ChatProducts("stad SHOE", false, null).Items);
        Assert.Equal("75.0000", priced["currentPrice"]);
        Assert.Equal("100", priced["targetPrice"]);
        Assert.Equal(candidate["version"], priced["version"]);
        Assert.IsType<MutationSucceeded>(mutations.Apply("save-item", form, fromChat: true).Value);
        var edited = query.Item("item1")!.Item;
        Assert.Equal("Keep me", edited["note"]);
        Assert.Equal("65.0000", edited["target_price"]);
        Assert.Equal(1L, edited["listing_revision"]);
        Assert.Null(edited["current_price"]);
        Assert.IsType<MutationConflict>(mutations.Apply("delete-item", form, fromChat: true).Value);
        Assert.IsType<MutationConflict>(mutations.Apply("save-item", form, fromChat: true).Value);
        fields["version"] = query.ChatVersion("item1");
        db.Execute("UPDATE tracked_items SET name='Newer edit' WHERE id='item1'");
        Assert.IsType<MutationConflict>(mutations.Apply("save-item", form, fromChat: true).Value);
        Assert.Equal("Newer edit", query.Item("item1")!.Item["name"]);
        fields["id"] = "old";
        fields["version"] = query.ChatVersion("old");
        Assert.IsType<MutationNotFound>(mutations.Apply("save-item", form, fromChat: true).Value);
        Assert.IsType<MutationSucceeded>(mutations.Apply("delete-item", form, fromChat: true).Value);
        Assert.Null(query.Item("old"));
        Assert.NotNull(query.Item("item1"));
    }

    [Fact]
    public void ProductFiltersCombineArchiveStatusAndTargetPrice()
    {
        using var fixture = new TestDatabase();
        var queries = new PriceQueries(fixture.Db);
        fixture.Db.Execute("""
            UPDATE tracked_items SET target_price='100',current_price='100',previous_price='120';
            INSERT INTO tracked_items(id,item_type,name,currency,current_price,target_price,archived_at,created_at,updated_at)
            VALUES ('above','Product','A','SEK','110','100',NULL,'now','now'),
                   ('low','Product','B','SEK','90','100','now','now','now'),
                   ('high','Product','C','SEK','110','100','now','now','now'),
                   ('unknown','Product','D','SEK',NULL,'100','now','now','now'),
                   ('no-target','Product','E','SEK','80',NULL,'now','now','now');
            """);

        string[] Items(params string[] filters) => queries.Products(filters, null, null, null)
            .Items.Select(row => (string)row.Item["id"]!).ToArray();

        Assert.Equal(["above", "item1"], Items());
        Assert.Equal(["item1"], Items("below"));
        Assert.Equal(["low", "high", "unknown", "no-target"], Items("archived"));
        Assert.Equal(["low"], Items("below", "archived"));
        Assert.Equal("120", Assert.Single(queries.Products(["below"], null, null, null).Items).Item["previous_price"]);
    }

    [Fact]
    public void ItemChartIncludesAllBestPricesInTimeOrder()
    {
        using var fixture = new TestDatabase();
        for (var index = 0; index < 83; index++)
        {
            var run = $"chart-{index}";
            fixture.RegisterRun(run);
            fixture.Save(100 + index, run, DateTimeOffset.UnixEpoch.AddDays(index).ToString("O"));
        }

        var history = new PriceQueries(fixture.Db).Item("item1")!.BestHistory;
        Assert.Equal(83, history.Count);
        Assert.Equal("100.0000", history[0]["price"]);
        Assert.Equal("101.0000", history[1]["price"]);
        Assert.Equal("182.0000", history[^1]["price"]);
    }

    [Fact]
    public void ChatRetryCreatesOneTrackedItemAndCannotOverwriteAnItem()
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
        Assert.Equal(id, Assert.IsType<MutationSucceeded>(mutations.Apply("save-item", new FormCollection(fields), fromChat: true).Value).ItemId);
        fields["name"] = "Changed";
        Assert.Equal(id, Assert.IsType<MutationSucceeded>(mutations.Apply("save-item", new FormCollection(fields), fromChat: true).Value).ItemId);
        var details = new PriceQueries(fixture.Db).Item(id)!;
        Assert.Equal("Notebook", details.Item["name"]);
        Assert.Equal("20.0000", details.Item["target_price"]);
        Assert.Null(details.Item["archived_at"]);
        Assert.Equal("example", details.Item["store"]);
        Assert.Equal("https://example.se/product?variant=1", details.Item["url"]);
        fields["id"] = "item1";
        Assert.IsType<InvalidMutation>(mutations.Apply("save-item", new FormCollection(fields), fromChat: true).Value);
    }

    [Fact]
    public void RejectedChatUrlRollsBackNewItemAndAllowsCorrectedRetry()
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

        var result = mutations.Apply("save-item", new FormCollection(fields), fromChat: true);
        Assert.Equal("Invalid product URL.", Assert.IsType<InvalidMutation>(result.Value).Message);
        Assert.Null(db.Scalar("SELECT id FROM tracked_items WHERE id=$id", ("$id", id)));

        fields["url"] = "https://example.com/product";
        var saved = mutations.Apply("save-item", new FormCollection(fields), fromChat: true);
        Assert.Equal(id, Assert.IsType<MutationSucceeded>(saved.Value).ItemId);
        Assert.Equal("Shop", db.Scalar("SELECT store FROM tracked_items WHERE id=$id", ("$id", id)));
    }

    [Fact]
    public void EditingNotesKeepsThePriceAndClearsAnOptionalTarget()
    {
        using var fixture = new TestDatabase();
        var db = fixture.Db;
        fixture.Save(12);
        db.Execute("UPDATE tracked_items SET target_price='15'");
        var saved = new PriceMutations(db).Apply("save-item", new FormCollection(new()
        {
            ["id"] = "item1", ["name"] = "Edited", ["currency"] = "SEK", ["target_price"] = "",
            ["listing_revision"] = "0", ["store"] = "Test Shop", ["url"] = "https://example.com",
            ["note"] = "Updated",
        }));
        Assert.Equal("/items/item1", Assert.IsType<MutationSucceeded>(saved.Value).Redirect);
        var item = new PriceQueries(db).Item("item1")!;
        Assert.Null(item.Item["target_price"]);
        Assert.Equal(0L, item.Item["listing_revision"]);
        Assert.Equal("12.0000", item.Item["current_price"]);
        Assert.Equal("Updated", item.Item["note"]);
    }

    [Fact]
    public void DatabaseFailureDuringListingEditRollsBackAndPropagates()
    {
        using var fixture = new TestDatabase();
        var db = fixture.Db;
        db.Execute("""
            CREATE TRIGGER reject_update BEFORE UPDATE ON tracked_items
            BEGIN SELECT RAISE(ABORT, 'update failed'); END;
            """);
        var form = new FormCollection(new()
        {
            ["id"] = "item1", ["name"] = "Edited", ["currency"] = "SEK",
            ["listing_revision"] = "0", ["store"] = "Replacement",
        });
        var mutations = new PriceMutations(db);
        Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(() => mutations.Apply("save-item", form));
        Assert.Equal("Test Shop", db.Scalar("SELECT store FROM tracked_items"));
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
            INSERT INTO tracked_items(id,item_type,name,currency,created_at,updated_at,store,url)
            VALUES ('other','Product','Other','SEK','now','now','Other Shop','https://example.com');
            UPDATE scrape_runs SET total_items=2,successful=2,status='Success' WHERE id='run1';
            """);
        var other = fixture.Job with { ItemId = "other", Store = "Other Shop" };
        db.InTransaction(() => new PriceStore(db).Save("run1", other, new("other", true, 110, null, TestDatabase.Observed)));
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
        Assert.Equal("other", Assert.Single(db.Rows("SELECT item_id FROM price_history"))["item_id"]);
        Assert.Equal("other", Assert.Single(db.Rows("SELECT item_id FROM scrape_results"))["item_id"]);
        var state = Assert.Single(db.Rows("SELECT item_id FROM best_price_states"));
        Assert.Equal("other", state["item_id"]);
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
        Assert.Equal("Test Shop", product.Item["store"]);
        Assert.Single(product.BestHistory);
        Assert.Single(db.Rows("SELECT p.id FROM price_history p JOIN scrape_results r ON r.id=p.scrape_result_id"));
    }

    [Fact]
    public void ProductEditsKeepHistoryAndRollBackAStaleEdit()
    {
        using var fixture = new TestDatabase();
        var db = fixture.Db;
        var mutations = new PriceMutations(db);
        var queries = new PriceQueries(db);

        var redirect = Apply("save-item", ("name", "Åpples"), ("currency", "sek"),
            ("target_price", "30"), ("store", "First Shop"), ("url", "https://example.com/product"));
        Assert.StartsWith("/items/", redirect);
        var item = redirect["/items/".Length..];
        var job = new ScrapeJob(item, 0, "Test", "First Shop", "https://example.com/product");
        var result = new ScrapeResult(item, true, 24, null, TestDatabase.Observed);
        Assert.Equal("Success", db.InTransaction(() => new PriceStore(db).Save("run1", job, result)).Status);
        var product = Assert.Single(queries.Products(["below"], "ÅP", "price", null).Items);
        Assert.True(product.BelowTarget);
        Assert.Equal("24.0000", product.Item["current_price"]);
        Assert.Equal("24.0000", product.Item["lowest_price"]);

        var stale = mutations.Apply("save-item", new FormCollection(new()
        {
            ["id"] = item, ["name"] = "Stale edit", ["currency"] = "SEK",
            ["listing_revision"] = "999", ["store"] = "Other Shop",
        }));
        Assert.IsType<MutationConflict>(stale.Value);
        Assert.Equal("Åpples", queries.Item(item)!.Item["name"]);

        Apply("save-item", ("id", item), ("name", "Test"), ("currency", "SEK"), ("listing_revision", "0"),
            ("store", "Second Shop"), ("url", "https://example.org/product"));
        var replaced = queries.Item(item)!;
        Assert.Equal(1L, replaced.Item["listing_revision"]);
        Assert.Equal(item, Assert.Single(queries.Products([], "second shop", null, null).Items).Item["id"]);
        Assert.Equal("First Shop", Assert.Single(queries.Runs("run1", null, null).Results!.Items)["store"]);
        Assert.Null(replaced.Item["current_price"]);
        Assert.Equal("24.0000", replaced.Item["lowest_price"]);

        fixture.RegisterRun("run2");
        var replacement = job with { ListingRevision = 1, Store = "Second Shop", Url = "https://example.org/product" };
        var quote = new ScrapeResult(item, true, 30, null, TestDatabase.Observed);
        db.InTransaction(() => new PriceStore(db).Save("run2", replacement, quote));
        var updated = queries.Item(item)!.Item;
        Assert.Equal("30.0000", updated["current_price"]);
        Assert.Equal("24.0000", updated["previous_price"]);
        Assert.Equal("24.0000", updated["lowest_price"]);

        Assert.Equal(2, queries.Item(item)!.BestHistory.Count);
        Assert.Equal("Second Shop", Assert.Single(queries.Runs("run2", null, null).Results!.Items)["store"]);
        Assert.Equal(2L, db.Scalar("SELECT COUNT(*) FROM price_history WHERE item_id=$item", ("$item", item)));

        string Apply(string operation, params (string Key, string Value)[] input)
        {
            var form = new FormCollection(input.ToDictionary(field => field.Key, field => new StringValues(field.Value)));
            return Assert.IsType<MutationSucceeded>(mutations.Apply(operation, form).Value).Redirect;
        }
    }

    [Fact]
    public void LatestPriceSetsTheBestPriceAndHistoryKeepsUnlinkedPrices()
    {
        using var fixture = new TestDatabase();
        fixture.SetBaseline();
        fixture.Save(10);

        var queries = new PriceQueries(fixture.Db);
        var item = queries.Item("item1")!;
        Assert.Equal("10.0000", item.Item["current_price"]);
        Assert.Equal("10.0000", item.Item["lowest_price"]);
        Assert.Equal("10.0000", Assert.Single(item.BestHistory)["price"]);
        Assert.Equal("100.0000", fixture.Db.Scalar("SELECT price FROM price_history WHERE scrape_result_id IS NULL"));
        Assert.Empty(queries.Alerts(null).Items);
    }

    [Fact]
    public void SelectedRunReportsSuccessfulScrape()
    {
        using var fixture = new TestDatabase();
        fixture.Save(10);
        var queries = new PriceQueries(fixture.Db);

        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        using var unselected = JsonDocument.Parse(JsonSerializer.Serialize(queries.Runs(null, null, null), options));
        Assert.False(unselected.RootElement.TryGetProperty("results", out _));
        using var selected = JsonDocument.Parse(JsonSerializer.Serialize(queries.Runs("run1", null, null), options));
        Assert.Equal("run1", selected.RootElement.GetProperty("selectedId").GetString());
        Assert.Equal("Success", selected.RootElement.GetProperty("results").GetProperty("items")[0]
            .GetProperty("result_status").GetString());
    }
}
