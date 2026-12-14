using System.Diagnostics;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PriceWatch.Scheduler;

internal sealed record NotificationItem(string Name, string Price, string Target, string Currency);

internal static class WindowsNotification
{
    public static IReadOnlyList<NotificationItem> TestItems { get; } =
        [new("PriceWatch test notification", "99.00", "100.00", "SEK")];

    public static Task SendAsync(IReadOnlyList<NotificationItem> items)
    {
        var (title, message) = Format(items);
        using var process = Process.GetCurrentProcess();
        if (process.SessionId == 0 || !Environment.UserInteractive)
            throw new InvalidOperationException("Desktop notifications require a signed-in Windows user.");

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                Show(title, message);
                completion.SetResult();
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }

    private static void Show(string title, string message)
    {
        using var lifetime = new ApplicationContext();
        using var icon = new NotifyIcon { Icon = SystemIcons.Information, Text = "PriceWatch", Visible = true };
        using var timer = new System.Windows.Forms.Timer { Interval = 9000 };
        timer.Tick += (_, _) => lifetime.ExitThread();
        icon.ShowBalloonTip(8000, title, message, ToolTipIcon.Info);
        timer.Start();
        Application.Run(lifetime);
    }

    internal static (string Title, string Message) Format(IReadOnlyList<NotificationItem> items)
    {
        if (items.Count is < 1 or > 200)
            throw new ArgumentException("Invalid notification item count.");
        var lines = items.Take(3).Select(item =>
            $"{Limit(Clean(item.Name), 48)}: {Clean(item.Price)} {Clean(item.Currency)} (target {Clean(item.Target)})").ToList();
        if (items.Count > 3)
            lines.Add($"+{items.Count - 3} more - see Notifications in PriceWatch");
        var title = items.Count == 1 ? "PriceWatch: price below target" : $"PriceWatch: {items.Count} prices below target";
        return (title, Limit(string.Join(Environment.NewLine, lines), 245));
    }

    private static string Clean(string value) => Regex.Replace(value, @"[\r\n\t]+", " ").Trim();
    private static string Limit(string value, int width) => value.Length > width ? value[..(width - 3)] + "..." : value;
}
