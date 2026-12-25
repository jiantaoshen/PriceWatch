using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace PriceWatch.Scheduler;

internal sealed record ScrapeJob(string ItemId, long SourceId, string Name, string Store, string Url, string ComparisonQuantity);

internal sealed record ScrapeResult(string ItemId, long SourceId, bool Ok, double? Price, string? Error, string? ObservedAt);

internal sealed class WorkerClient(string root)
{
    private static readonly JsonSerializerOptions Protocol = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private static readonly UTF8Encoding Utf8 = new(false);
    private readonly string executable = Path.Combine(root, "backend", "PlaywrightWorker", "bin", "Release", "net11.0", "PlaywrightWorker.exe");

    public async Task CheckAsync(CancellationToken cancellationToken = default)
    {
        var response = await RunProcessAsync("--check-browser", null, TimeSpan.FromSeconds(15), cancellationToken);
        if (response.ExitCode != 0)
            throw new InvalidOperationException(response.Stderr.Trim() is { Length: > 0 } error
                ? error : $"Playwright worker check failed with exit code {response.ExitCode}.");
    }

    public async Task<IReadOnlyList<ScrapeResult>> RunAsync(IReadOnlyList<ScrapeJob> jobs, TextWriter errors)
    {
        try
        {
            var request = JsonSerializer.Serialize(new
            {
                Headless = true,
                Jobs = jobs.Select(job => new { job.ItemId, job.SourceId, job.Name, job.Store, job.Url }),
            }, Protocol);
            var response = await RunProcessAsync(null, request, TimeSpan.FromMinutes(20));
            await errors.WriteAsync(response.Stderr);
            if (response.Stdout.Length == 0 && response.ExitCode != 0)
                throw new InvalidOperationException($"Playwright worker exited with code {response.ExitCode}.");
            var payload = JsonSerializer.Deserialize<WorkerResponse>(response.Stdout, Protocol);
            if (response.ExitCode != 0 || !string.IsNullOrEmpty(payload?.Error))
                throw new InvalidOperationException($"Playwright worker failed: {payload?.Error ?? "nonzero exit"}");
            return payload?.Results ?? [];
        }
        catch (Exception error) when (error is JsonException or IOException or InvalidOperationException or Win32Exception)
        {
            await errors.WriteLineAsync($"Worker failure: {error.Message}");
            return [];
        }
    }

    private async Task<(int ExitCode, string Stdout, string Stderr)> RunProcessAsync(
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
            return (child.ExitCode, await stdout, await stderr);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            Stop(child);
            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidOperationException("Playwright worker timed out.");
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

    private sealed record WorkerResponse(ScrapeResult[]? Results, string? Error);
}
