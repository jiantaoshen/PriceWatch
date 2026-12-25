using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace PriceWatch.Scheduler;

internal sealed record ScrapeJob(string ItemId, long SourceId, string Name, string Store, string Url, string ComparisonQuantity);

internal sealed record ScrapeResult(string ItemId, long SourceId, bool Ok, double? Price, string? Error, string? ObservedAt);

internal union WorkerRunResult(WorkerCompleted, WorkerFailed, WorkerTimedOut);
internal sealed record WorkerCompleted(IReadOnlyList<ScrapeResult> Results);
internal sealed record WorkerFailed(string Message);
internal sealed record WorkerTimedOut();

internal sealed class WorkerClient(string root)
{
    private static readonly JsonSerializerOptions Protocol = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private static readonly UTF8Encoding Utf8 = new(false);
    private readonly string executable = Path.Combine(root, "backend", "PlaywrightWorker", "bin", "Release", "net11.0", "PlaywrightWorker.exe");

    public async Task CheckAsync(CancellationToken cancellationToken = default)
    {
        var response = await RunProcessAsync("--check-browser", null, TimeSpan.FromSeconds(15), cancellationToken)
            ?? throw new InvalidOperationException("Playwright worker timed out.");
        if (response.ExitCode != 0)
            throw new InvalidOperationException(response.Stderr.Trim() is { Length: > 0 } error
                ? error : $"Playwright worker check failed with exit code {response.ExitCode}.");
    }

    public async Task<WorkerRunResult> RunAsync(IReadOnlyList<ScrapeJob> jobs, TextWriter errors)
    {
        var request = JsonSerializer.Serialize(new
        {
            Headless = true,
            Jobs = jobs.Select(job => new { job.ItemId, job.SourceId, job.Name, job.Store, job.Url }),
        }, Protocol);
        ProcessResponse? response;
        try
        {
            response = await RunProcessAsync(null, request, TimeSpan.FromMinutes(20));
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or Win32Exception or UnauthorizedAccessException)
        {
            await errors.WriteLineAsync($"Worker failure: {error.Message}");
            return new WorkerFailed(error is FileNotFoundException
                ? "Playwright worker is missing."
                : "Could not start or communicate with the Playwright worker.");
        }

        if (response is null)
            return new WorkerTimedOut();
        await errors.WriteAsync(response.Stderr);
        return ParseResponse(response.ExitCode, response.Stdout);
    }

    internal static WorkerRunResult ParseResponse(int exitCode, string stdout)
    {
        if (exitCode != 0)
            return new WorkerFailed($"Playwright worker exited with code {exitCode}.");

        WorkerResponse? payload;
        try { payload = JsonSerializer.Deserialize<WorkerResponse>(stdout, Protocol); }
        catch (JsonException) { return new WorkerFailed("Playwright worker returned invalid JSON."); }

        if (!string.IsNullOrEmpty(payload?.Error))
            return new WorkerFailed("Playwright worker reported a failure.");
        if (payload?.Results is null || payload.Results.Any(result => result is null || string.IsNullOrEmpty(result.ItemId)))
            return new WorkerFailed("Playwright worker returned an invalid response.");
        return new WorkerCompleted(payload.Results);
    }

    // A deadline returns no response. Caller cancellation still propagates.
    private async Task<ProcessResponse?> RunProcessAsync(
        string? argument, string? input, TimeSpan limit, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(executable))
            throw new FileNotFoundException("Playwright worker is missing. Run: dotnet build backend/Api -c Release", executable);

        var options = new ProcessStartInfo(executable)
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = Utf8,
            StandardOutputEncoding = Utf8,
            StandardErrorEncoding = Utf8,
        };
        if (argument is not null)
            options.ArgumentList.Add(argument);

        using var child = Process.Start(options) ?? throw new InvalidOperationException("Could not start the Playwright worker.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(limit);
        var stdout = child.StandardOutput.ReadToEndAsync(deadline.Token);
        var stderr = child.StandardError.ReadToEndAsync(deadline.Token);
        try
        {
            if (input is not null)
            {
                await child.StandardInput.WriteAsync(input.AsMemory(), deadline.Token);
                await child.StandardInput.FlushAsync(deadline.Token);
            }
            child.StandardInput.Close();
            await Task.WhenAll(child.WaitForExitAsync(deadline.Token), stdout, stderr);
            return new ProcessResponse(child.ExitCode, await stdout, await stderr);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            Stop(child);
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
        catch (IOException)
        {
            Stop(child);
            throw;
        }
    }

    private static void Stop(Process child)
    {
        if (!child.HasExited)
        {
            try { child.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) when (child.HasExited)
            {
                // The worker exited between HasExited and Kill.
                return;
            }
        }
    }

    private sealed record ProcessResponse(int ExitCode, string Stdout, string Stderr);
    private sealed record WorkerResponse(ScrapeResult[]? Results, string? Error);
}
