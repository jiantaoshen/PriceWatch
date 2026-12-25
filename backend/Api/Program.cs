using System.Text;

namespace PriceWatch.Scheduler;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var cli = new CommandLine(Console.Out, Console.Error);
        if (!OperatingSystem.IsWindows())
            return cli.Fail("Windows Task Scheduler is only available on Windows.");

        try
        {
            var root = Directory.GetCurrentDirectory();
            var worker = new WorkerClient(root);
            var runner = new ScrapeRunner(worker.RunAsync, WindowsNotification.SendAsync);
            var manager = new ScheduleManager(root, worker.CheckAsync);

            switch (args)
            {
                case [] or ["serve"]:
                    await LocalApi.Build(root, manager).RunAsync();
                    return 0;

                case [ScrapeLauncher.Command, var database] when ScrapeLauncher.IsDatabasePath(database):
                    return await ScrapeLauncher.RunAsync(root, database, runner);

                case [ScrapeLauncher.Command, ..]:
                    return cli.Fail($"Expected {ScrapeLauncher.Command} followed by one absolute database path.");

                case ["scrape"] or ["scrape", _]:
                    var path = args.ElementAtOrDefault(1) ?? Environment.GetEnvironmentVariable("PRICEWATCH_SQLITE_PATH");
                    return await runner.RunAsync(ScrapeLauncher.GetDatabasePath(root, path), Console.Out, Console.Error);

                case ["check-worker"]:
                    await worker.CheckAsync();
                    return 0;

                case ["check-db"] or ["smoke-db"]:
                    var databasePath = ScrapeLauncher.GetDatabasePath(root, Environment.GetEnvironmentVariable("PRICEWATCH_SQLITE_PATH"));
                    return cli.Success(args[0] == "check-db"
                        ? DatabaseVerifier.Check(databasePath)
                        : DatabaseVerifier.Smoke(databasePath));

                case ["notification-test"]:
                    await WindowsNotification.SendAsync(WindowsNotification.TestItems);
                    return cli.Success("Notification submitted to Windows Shell.");

                case ["verify"]:
                    var verification = await ProjectVerifier.RunAsync(root, manager, worker);
                    return cli.Write(verification, "All verification checks passed.");

                default:
                    return cli.Write(await manager.ExecuteAsync(ScheduleCommand.Parse(args)));
            }
        }
        catch (FileNotFoundException error) when (args is ["check-db"] or ["smoke-db"])
        {
            return cli.Fail(error.Message, 2);
        }
        catch (Exception error) when (CommandLine.DescribeFailure(error) is { } message)
        {
            return cli.Fail(message);
        }
    }
}
