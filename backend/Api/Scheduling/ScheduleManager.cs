using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Xml.Linq;

namespace PriceWatch.Scheduler;

[SupportedOSPlatform("windows")]
internal sealed class ScheduleManager(string root, WorkerClient worker)
{
    internal const string LaunchUpdateMessage = "Open Schedule and select Save schedule to update the legacy task action.";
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
            var original = existing is null ? null : RequireManaged(existing, sid);
            await SaveAsync(folder, command, original, sid);
            var registered = GetTask(folder);
            RequireManaged(registered, sid);
            return Describe(registered, sid);
        }

        var installedDefinition = RequireManaged(existing, sid);
        if (command.Operation is "run" or "enable" && NeedsLaunchUpdate(installedDefinition))
            throw new InvalidOperationException(LaunchUpdateMessage);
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

    private async Task SaveAsync(object folder, ScheduleCommand command, XElement? original, string sid)
    {
        var oldAction = original?.Element(TaskDefinition.Ns + "Actions")?.Element(TaskDefinition.Ns + "Exec");
        var saved = definition.ReadLaunch(oldAction);
        var configured = Environment.GetEnvironmentVariable("PRICEWATCH_SQLITE_PATH");
        var dbPath = ScrapeLauncher.GetDatabasePath(root,
            string.IsNullOrEmpty(configured) ? saved?.DatabasePath : configured);
        if (!File.Exists(dbPath))
            throw new InvalidOperationException($"SQLite database not found: {dbPath}");

        await worker.CheckAsync();

        // Avoid overwriting changes made while the worker preflight was running.
        if (original is not null && !XNode.DeepEquals(original, RequireManaged(GetTask(folder), sid)))
            throw new InvalidOperationException("The schedule changed during setup. Refresh and save again.");
        var ns = TaskDefinition.Ns;
        var enabled = (bool?)original?.Element(ns + "Settings")?.Element(ns + "Enabled") ?? true;
        var xml = definition.Create(command, sid, dbPath, enabled).ToString(SaveOptions.DisableFormatting);
        ((dynamic)folder).RegisterTask(TaskDefinition.Name, xml, original is not null ? UpdateTask : CreateTask,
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
            unchecked((uint)(int)task.LastTaskResult), frequency, at, days,
            mismatch is null && NeedsLaunchUpdate(xml));
    }

    private bool NeedsLaunchUpdate(XElement task) =>
        definition.ReadLaunch(task.Element(TaskDefinition.Ns + "Actions")?.Element(TaskDefinition.Ns + "Exec"))?.RequiresLaunchUpdate == true;

    private XElement RequireManaged(object? task, string sid)
    {
        if (task is null)
            throw new InvalidOperationException("Task not installed. Save a schedule first.");
        var xml = ReadDefinition(task);
        var reason = definition.GetMismatch(xml, sid, ResolveSid);
        if (reason is not null)
            throw new InvalidOperationException($"Cannot control the existing task. {reason}");
        return xml;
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

}

internal sealed record TaskStatus(
    bool Installed, bool Managed, string? MismatchReason = null, string? State = null,
    string? NextRun = null, string? LastRun = null, uint? LastResult = null,
    string? Frequency = null, string? At = null, string[]? Days = null, bool RequiresLaunchUpdate = false);
