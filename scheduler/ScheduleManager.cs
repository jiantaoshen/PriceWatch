using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Xml.Linq;

namespace PriceWatch.Scheduler;

[SupportedOSPlatform("windows")]
internal sealed class ScheduleManager(string root)
{
    private const int CreateTask = 2;
    private const int UpdateTask = 4;
    private const int InteractiveToken = 3;
    private const int FileNotFound = unchecked((int)0x80070002);
    private readonly TaskDefinition definition = new(root);

    public async Task<TaskStatus> ExecuteAsync(ScheduleCommand command)
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!)!;
        service.Connect();
        object folder = service.GetFolder(@"\");
        var existing = GetTask(folder);
        if (existing is null && command.Operation == "status")
            return new(false, false);

        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User?.Value ?? throw new InvalidOperationException("Could not identify the current Windows user.");
        if (command.Operation == "status")
            return Describe(existing, sid);

        if (command.Operation == "save")
        {
            if (existing is not null)
                RequireManaged(existing, sid);
            await SaveAsync(folder, command, existing is not null, sid);
            var registered = GetTask(folder);
            RequireManaged(registered, sid);
            return Describe(registered, sid);
        }

        RequireManaged(existing, sid);
        dynamic task = existing!;
        switch (command.Operation)
        {
            case "run": task.Run(null); break;
            case "stop": task.Stop(0); break;
            case "enable": task.Enabled = true; break;
            case "disable": task.Enabled = false; break;
            case "remove": ((dynamic)folder).DeleteTask(TaskDefinition.Name, 0); break;
        }
        return Describe(GetTask(folder), sid);
    }

    private static object? GetTask(object folder)
    {
        try
        {
            return ((dynamic)folder).GetTask(TaskDefinition.Name);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (COMException error) when (error.HResult == FileNotFound)
        {
            return null;
        }
    }

    private async Task SaveAsync(object folder, ScheduleCommand command, bool updating, string sid)
    {
        var configured = Environment.GetEnvironmentVariable("PRICEWATCH_SQLITE_PATH");
        var dbPath = Path.GetFullPath(string.IsNullOrEmpty(configured) ? @"data\pricewatch.sqlite3" : configured, root);
        if (!File.Exists(dbPath))
            throw new InvalidOperationException($"SQLite database not found: {dbPath}");

        var python = FindPython(command.PythonPath);
        await CheckWorkerAsync(python);
        var xml = definition.Create(command, sid, python, dbPath).ToString(SaveOptions.DisableFormatting);

        // Check the task again after the preflight and keep creation and updates distinct.
        // Creating must fail if another task claimed the name in the meantime.
        if (updating)
            RequireManaged(GetTask(folder), sid);
        ((dynamic)folder).RegisterTask(TaskDefinition.Name, xml, updating ? UpdateTask : CreateTask,
            sid, null, InteractiveToken, null);
    }

    private TaskStatus Describe(object? registered, string sid)
    {
        if (registered is null)
            return new(false, false);

        dynamic task = registered;
        var xml = ReadDefinition(registered);
        var mismatch = definition.GetMismatch(xml, sid, ResolveSid);
        var (frequency, at, days) = TaskDefinition.ReadSchedule(xml);
        var state = ((int)task.State) switch
        {
            1 => "Disabled",
            2 => "Queued",
            3 => "Ready",
            4 => "Running",
            _ => "Unknown",
        };
        return new(true, mismatch is null, mismatch, state,
            FormatDate((DateTime)task.NextRunTime), FormatDate((DateTime)task.LastRunTime),
            unchecked((uint)(int)task.LastTaskResult), frequency, at, days);
    }

    private void RequireManaged(object? task, string sid)
    {
        if (task is null)
            throw new InvalidOperationException("Task not installed. Save a schedule first.");
        var reason = definition.GetMismatch(ReadDefinition(task), sid, ResolveSid);
        if (reason is not null)
            throw new InvalidOperationException($"Cannot control the existing task. {reason}");
    }

    private static XElement ReadDefinition(object task) => XElement.Parse((string)((dynamic)task).Xml);

    private static string? ResolveSid(string user)
    {
        try
        {
            return user.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase)
                ? new SecurityIdentifier(user).Value
                : ((SecurityIdentifier)new NTAccount(user).Translate(typeof(SecurityIdentifier))).Value;
        }
        catch (Exception error) when (error is ArgumentException or IdentityNotMappedException)
        {
            return null;
        }
    }

    private static string? FormatDate(DateTime value) => value.Year > 2000
        ? DateTime.SpecifyKind(value, DateTimeKind.Local).ToString("o", CultureInfo.InvariantCulture)
        : null;

    private string FindPython(string? requested)
    {
        var venv = Path.Combine(root, ".venv", "Scripts", "python.exe");
        var python = !string.IsNullOrEmpty(requested) ? requested
            : File.Exists(venv) ? venv
            : Environment.GetEnvironmentVariable("PRICEWATCH_PYTHON");
        if (string.IsNullOrEmpty(python))
        {
            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            python = path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                .Select(entry => entry.Trim('"')).Where(Path.IsPathFullyQualified)
                .Select(directory => Path.Combine(directory, "python.exe")).FirstOrDefault(File.Exists);
        }
        if (python is null)
            throw new InvalidOperationException("Python was not found. Set PRICEWATCH_PYTHON to the full executable path.");
        if (!Path.IsPathFullyQualified(python) || !File.Exists(python))
            throw new InvalidOperationException($"A valid absolute Python executable path is required: {python}");
        return Path.GetFullPath(python);
    }

    private async Task CheckWorkerAsync(string python)
    {
        var options = new ProcessStartInfo(python)
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        options.ArgumentList.Add(Path.Combine(root, "scraper", "run_once.py"));
        options.ArgumentList.Add("--check-worker");

        using var process = Process.Start(options) ?? throw new InvalidOperationException("Could not start Python.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await Task.WhenAll(process.WaitForExitAsync(timeout.Token), stdout, stderr);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) when (process.HasExited) { }
            }
            throw new InvalidOperationException("The Playwright worker check timed out.");
        }
        if (process.ExitCode != 0)
        {
            var output = $"{await stdout}\n{await stderr}".Trim();
            throw new InvalidOperationException(output.Length > 0 ? output : "The Playwright worker check failed.");
        }
    }
}

internal sealed record TaskStatus(
    bool Installed, bool Managed, string? MismatchReason = null, string? State = null,
    string? NextRun = null, string? LastRun = null, uint? LastResult = null,
    string? Frequency = null, string? At = null, string[]? Days = null);
