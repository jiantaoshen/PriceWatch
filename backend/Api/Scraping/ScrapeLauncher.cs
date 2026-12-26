namespace PriceWatch.Scheduler;

internal static class ScrapeLauncher
{
    public const string Command = "launch-scrape";

    internal static bool IsDatabasePath(string path) =>
        Path.IsPathFullyQualified(path) && !path.Contains('"') && path.IndexOfAny(Path.GetInvalidPathChars()) < 0;

    public static async Task<int> RunAsync(string root, string databasePath, ScrapeRunner runner)
    {
        var logDirectory = Path.Combine(root, "logs");
        var summaryLog = Path.Combine(logDirectory, "scheduler.log");

        try
        {
            Directory.CreateDirectory(logDirectory);
            if (!File.Exists(databasePath))
                throw new InvalidOperationException($"SQLite database was not found: {databasePath}");

            var name = $"scrape-{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Environment.ProcessId}";
            await using var stdout = new StreamWriter(OpenLog(logDirectory, name + ".stdout.log"));
            await using var stderr = new StreamWriter(OpenLog(logDirectory, name + ".stderr.log"));
            WriteSummary(summaryLog, "Started");
            var exitCode = await runner.RunAsync(databasePath, stdout, stderr);
            await Task.WhenAll(stdout.FlushAsync(), stderr.FlushAsync());
            WriteSummary(summaryLog, $"Finished exit={exitCode}");
            return exitCode;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            Console.Error.WriteLine(error.Message);
            try { WriteSummary(summaryLog, $"Error: {error.Message}"); }
            catch (Exception logError) when (logError is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"Could not write scheduler.log: {logError.Message}");
            }
            return 2;
        }
    }

    internal static string GetDatabasePath(string root, string? configured) =>
        Path.GetFullPath(string.IsNullOrEmpty(configured) ? @"data\pricewatch.sqlite3" : configured, root);

    private static FileStream OpenLog(string directory, string name) =>
        new(Path.Combine(directory, name), FileMode.CreateNew, FileAccess.Write, FileShare.Read,
            bufferSize: 4096, useAsync: true);

    private static void WriteSummary(string file, string message) =>
        File.AppendAllText(file, $"{DateTimeOffset.Now:o} {message}{Environment.NewLine}");

}
