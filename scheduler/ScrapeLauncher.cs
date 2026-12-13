using System.ComponentModel;
using System.Diagnostics;

namespace PriceWatch.Scheduler;

internal static class ScrapeLauncher
{
    public const string Command = "launch-scrape";

    public static async Task<int> RunAsync(string root, string pythonPath, string? databasePath)
    {
        var logDirectory = Path.Combine(root, "logs");
        var summaryLog = Path.Combine(logDirectory, "scheduler.log");

        try
        {
            Directory.CreateDirectory(logDirectory);
            var dbPath = GetDatabasePath(root, databasePath);
            if (!Path.IsPathFullyQualified(pythonPath) || !File.Exists(pythonPath))
                throw new InvalidOperationException($"Python was not found at an absolute path: {pythonPath}");
            if (!File.Exists(dbPath))
                throw new InvalidOperationException($"SQLite database was not found: {dbPath}");

            var options = CreateStartInfo(root, pythonPath);
            options.Environment["PRICEWATCH_SQLITE_PATH"] = dbPath;
            var name = $"scrape-{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Environment.ProcessId}";
            await using var stdout = OpenLog(logDirectory, name + ".stdout.log");
            await using var stderr = OpenLog(logDirectory, name + ".stderr.log");
            WriteSummary(summaryLog, "Started");
            using var process = Process.Start(options) ?? throw new InvalidOperationException("Could not start Python.");
            await Task.WhenAll(
                CopyOutputAsync(process, process.StandardOutput.BaseStream, stdout),
                CopyOutputAsync(process, process.StandardError.BaseStream, stderr),
                process.WaitForExitAsync());
            await Task.WhenAll(stdout.FlushAsync(), stderr.FlushAsync());
            WriteSummary(summaryLog, $"Finished exit={process.ExitCode}");
            return process.ExitCode;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException)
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

    internal static ProcessStartInfo CreateStartInfo(string root, string pythonPath)
    {
        var options = new ProcessStartInfo(pythonPath)
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        options.ArgumentList.Add(Path.Combine(root, "scraper", "run_once.py"));
        return options;
    }

    private static FileStream OpenLog(string directory, string name) =>
        new(Path.Combine(directory, name), FileMode.CreateNew, FileAccess.Write, FileShare.Read,
            bufferSize: 4096, useAsync: true);

    private static void WriteSummary(string file, string message) =>
        File.AppendAllText(file, $"{DateTimeOffset.Now:o} {message}{Environment.NewLine}");

    private static async Task CopyOutputAsync(Process process, Stream source, Stream destination)
    {
        try
        {
            await source.CopyToAsync(destination);
        }
        catch (IOException)
        {
            // End the child if a log write fails and leaves its output pipe undrained.
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) when (process.HasExited) { }
            }
            throw;
        }
    }
}
