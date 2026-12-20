using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace PriceWatch.Scheduler;

internal static class Program
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("Windows Task Scheduler is only available on Windows.");
            return 1;
        }

        var root = Directory.GetCurrentDirectory();
        var worker = new WorkerClient(root);
        try
        {
            if (args is [] or ["serve"])
            {
                await LocalApi.Build(root, worker).RunAsync();
                return 0;
            }
            if (args is [ScrapeLauncher.Command, ..] && args.Length <= 3)
            {
                // Older registered actions included a Python path before the database.
                var database = args.Length > 1 ? args[^1] : null;
                return await ScrapeLauncher.RunAsync(root, database, new(worker.RunAsync, WindowsNotification.SendAsync));
            }
            if (args is ["scrape", ..] && args.Length <= 2)
            {
                var configured = args.Length == 2 ? args[1] : Environment.GetEnvironmentVariable("PRICEWATCH_SQLITE_PATH");
                var runner = new ScrapeRunner(worker.RunAsync, WindowsNotification.SendAsync);
                return await runner.RunAsync(ScrapeLauncher.GetDatabasePath(root, configured), Console.Out, Console.Error);
            }
            if (args is ["check-worker"])
            {
                await worker.CheckAsync();
                return 0;
            }
            if (args is ["notification-test"])
            {
                await WindowsNotification.SendAsync(WindowsNotification.TestItems);
                Console.WriteLine("Notification submitted to Windows Shell.");
                return 0;
            }
            var manager = new ScheduleManager(root, worker);
            if (args is ["verify"])
            {
                await ProjectVerifier.RunAsync(root, manager, worker);
                return 0;
            }
            var command = ScheduleCommand.Parse(args);
            Console.WriteLine(JsonSerializer.Serialize(await manager.ExecuteAsync(command), Json));
            return 0;
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Windows Task Scheduler failed (0x{error.HResult:X8}): {error.Message.Trim()}");
            return 1;
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or IOException
            or System.ComponentModel.Win32Exception or XmlException
            or System.Security.SecurityException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }
}
