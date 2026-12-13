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
        if (args is [ScrapeLauncher.Command, var python])
            return await ScrapeLauncher.RunAsync(root, python, null);
        if (args is [ScrapeLauncher.Command, var configuredPython, var database])
            return await ScrapeLauncher.RunAsync(root, configuredPython, database);

        try
        {
            var command = ScheduleCommand.Parse(args);
            var manager = new ScheduleManager(root);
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
