namespace PriceWatch.Scheduler.Tests;

public class PriceAlertTests
{
    [Theory]
    [InlineData("UPDATE tracked_items SET target_price='11'", TestDatabase.Start)]
    [InlineData("UPDATE tracked_items SET target_price=NULL", TestDatabase.Start)]
    [InlineData("UPDATE tracked_items SET archived_at='now'", TestDatabase.Start)]
    [InlineData("UPDATE tracked_items SET current_price=NULL", TestDatabase.Start)]
    [InlineData("SELECT 1", "2026-11-02T00:00:00+00:00")]
    public async Task IneligibleOrOldStateIsNotSent(string change, string started)
    {
        using var fixture = Eligible();
        fixture.Db.Execute(change);
        Assert.Equal(0, await PriceAlerts.SendAsync(fixture.Db, started, fixture.NewStates,
            _ => throw new InvalidOperationException("Unexpected notification"), TextWriter.Null));
        Assert.Equal(0L, fixture.Db.Scalar("SELECT COUNT(*) FROM price_alert_events"));
    }

    [Fact]
    public async Task SourceChangeDuringScrapeCannotTriggerAnAlert()
    {
        using var fixture = Eligible();
        fixture.Db.Execute("""
            INSERT INTO item_sources(id,item_id,store,created_at,updated_at)
            VALUES (2,'item1','Other shop','now','now');
            INSERT INTO price_history(item_id,source_id,price,recorded_at)
            VALUES ('item1',2,'10.0000','2026-10-01');
            """);
        BestPrices.Refresh(fixture.Db, "item1", TestDatabase.Observed);
        Assert.Equal("10.0000", fixture.Db.Scalar("SELECT current_price FROM tracked_items"));
        Assert.Equal(0, await PriceAlerts.SendAsync(fixture.Db, TestDatabase.Start, fixture.NewStates,
            _ => throw new InvalidOperationException("Unexpected notification"), TextWriter.Null));
        Assert.Empty(fixture.Db.Rows("SELECT id FROM price_alert_events"));
    }

    [Theory]
    [InlineData("Sent")]
    [InlineData("Failed")]
    [InlineData("Pending")]
    public async Task ExistingEventIsNotSentAgain(string status)
    {
        using var fixture = Eligible();
        fixture.Db.Execute("""
            INSERT INTO price_alert_events(item_id,best_price_state_id,price,target_price,status,created_at)
            SELECT item_id,id,price,'20.0000',$status,'now' FROM best_price_states
            """, ("$status", status));
        Assert.Equal(0, await PriceAlerts.SendAsync(fixture.Db, TestDatabase.Start, fixture.NewStates,
            _ => throw new InvalidOperationException("Unexpected notification"), TextWriter.Null));
        Assert.Equal(status, fixture.Db.Scalar("SELECT status FROM price_alert_events"));
    }

    [Fact]
    public async Task EqualPricesAndLargeDropsCanNotifyOncePerState()
    {
        using var fixture = Eligible();
        fixture.Db.Execute("UPDATE tracked_items SET target_price='12'");
        var delivered = new List<NotificationItem>();
        Task Deliver(IReadOnlyList<NotificationItem> items)
        {
            delivered.Add(Assert.Single(items));
            return Task.CompletedTask;
        }

        Assert.Equal(1, await PriceAlerts.SendAsync(fixture.Db, TestDatabase.Start, fixture.NewStates, Deliver, TextWriter.Null));
        Assert.Equal(0, await PriceAlerts.SendAsync(fixture.Db, TestDatabase.Start, fixture.NewStates, Deliver, TextWriter.Null));
        fixture.RegisterRun("run2");
        Assert.Equal("Success", fixture.Save(1.5, "run2", "2026-11-02T12:00:00+00:00"));
        Assert.Equal(1, await PriceAlerts.SendAsync(fixture.Db, TestDatabase.Start, fixture.NewStates, Deliver, TextWriter.Null));
        Assert.Equal(0, await PriceAlerts.SendAsync(fixture.Db, TestDatabase.Start, fixture.NewStates, Deliver, TextWriter.Null));
        Assert.Equal(["12.0000", "1.5000"], delivered.Select(item => item.Price));
        fixture.Db.Execute("UPDATE tracked_items SET target_price='30'");
        var alerts = new PriceQueries(fixture.Db).Alerts(null).Items;
        Assert.Equal(["1.5000", "12.0000"], alerts.Select(alert => (string)alert["price"]!));
        Assert.All(alerts, alert =>
        {
            Assert.Equal("Sent", alert["status"]);
            Assert.Equal("12", alert["target_price"]);
        });
    }

    [Fact]
    public async Task FailedSubmissionIsRecordedAndNotRetried()
    {
        using var fixture = Eligible();
        var attempted = 0;
        Task Deliver(IReadOnlyList<NotificationItem> items)
        {
            attempted++;
            throw new InvalidOperationException("Desktop not available");
        }

        using var errors = new StringWriter();
        Assert.Equal(0, await PriceAlerts.SendAsync(fixture.Db, TestDatabase.Start, fixture.NewStates, Deliver, errors));
        Assert.Contains("Desktop not available", errors.ToString());
        Assert.Equal(0, await PriceAlerts.SendAsync(fixture.Db, TestDatabase.Start, fixture.NewStates, Deliver, TextWriter.Null));
        Assert.Equal(1, attempted);
        Assert.Equal("Failed", fixture.Db.Scalar("SELECT status FROM price_alert_events"));
        Assert.Equal(PriceAlerts.DeliveryError, fixture.Db.Scalar("SELECT error FROM price_alert_events"));
        fixture.Db.Execute("UPDATE price_alert_events SET error='private notification diagnostics'");
        Assert.Equal(PriceAlerts.DeliveryError, Assert.Single(new PriceQueries(fixture.Db).Alerts(null).Items)["error"]);
    }

    private static TestDatabase Eligible()
    {
        var fixture = new TestDatabase();
        fixture.Db.Execute("UPDATE tracked_items SET target_price='20'");
        fixture.Save(12);
        return fixture;
    }
}
