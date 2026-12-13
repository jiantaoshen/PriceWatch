using System.Diagnostics;

namespace PriceWatch.Scheduler;

internal static class ProjectVerifier
{
    public static async Task RunAsync(string root, ScheduleManager manager, WorkerClient worker)
    {
        var database = ScrapeLauncher.GetDatabasePath(root, Environment.GetEnvironmentVariable("PRICEWATCH_SQLITE_PATH"));
        if (!File.Exists(database))
            throw new FileNotFoundException($"SQLite database not found: {database}");

        const string next = "node_modules/next/dist/bin/next";
        const string tsc = "node_modules/typescript/bin/tsc";
        if (!File.Exists(Path.Combine(root, next)) || !File.Exists(Path.Combine(root, tsc)))
            throw new InvalidOperationException("Run npm install from the project folder before verification.");

        await worker.CheckAsync();
        await RunStepAsync(root, "dotnet.exe", "run", "--project", "scraper/PlaywrightWorker.Tests", "-c", "Release");
        // The verifier runs from the already-built scheduler executable.
        await RunStepAsync(root, "dotnet.exe", "run", "--project", "tests", "-c", "Release", "-p:BuildProjectReferences=false");
        await RunStepAsync(root, "node.exe", "scripts/check-db.mjs");
        await RunStepAsync(root, "node.exe", "scripts/smoke-db.mjs");
        await RunStepAsync(root, "node.exe", next, "build");
        await RunStepAsync(root, "node.exe", tsc, "--noEmit");

        Console.WriteLine("Checking Windows Task Scheduler status...");
        var status = await manager.ExecuteAsync(new("status"));
        if (status.Installed && !status.Managed)
            throw new InvalidOperationException(status.MismatchReason ?? "The installed task does not belong to PriceWatch.");
        if (status.RequiresLaunchUpdate)
            throw new InvalidOperationException(ScheduleManager.LaunchUpdateMessage);
        Console.WriteLine("All verification checks passed.");
    }

    private static async Task RunStepAsync(string root, string executable, params string[] arguments)
    {
        var label = $"{executable} {string.Join(' ', arguments)}";
        Console.WriteLine($"\n> {label}");
        var options = new ProcessStartInfo(executable) { WorkingDirectory = root, UseShellExecute = false };
        foreach (var argument in arguments)
            options.ArgumentList.Add(argument);
        using var process = Process.Start(options) ?? throw new InvalidOperationException($"Could not start {executable}.");
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"{label} failed with exit code {process.ExitCode}.");
    }
}
