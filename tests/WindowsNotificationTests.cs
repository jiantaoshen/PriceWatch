namespace PriceWatch.Scheduler.Tests;

public class WindowsNotificationTests
{
    [Fact]
    public void SummaryShowsThreeItemsAndStripsControlWhitespace()
    {
        var (title, message) = WindowsNotification.Format([
            new("First\nitem", " 99.00 ", "100", "SEK"),
            new("Second", "98", "100", "SEK"),
            new("Third", "97", "100", "SEK"),
            new("Fourth", "96", "100", "SEK"),
        ]);
        Assert.Equal("PriceWatch: 4 prices below target", title);
        Assert.Contains("First item: 99.00 SEK (target 100)", message);
        Assert.Contains("+1 more", message);
        Assert.DoesNotContain("Fourth", message);
    }
}
