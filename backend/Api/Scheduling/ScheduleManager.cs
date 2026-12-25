using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Xml.Linq;

namespace PriceWatch.Scheduler;

[SupportedOSPlatform("windows")]
internal sealed class ScheduleManager(string root, Func<CancellationToken, Task> checkWorker)
{
    private const int CreateTask = 2;
    private const int UpdateTask = 4;
    private const int InteractiveToken = 3;
    private const int FileNotFound = unchecked((int)0x80070002);
    private readonly TaskDefinition definition = new(root);

    public Task<ScheduleResult> ExecuteAsync(ScheduleCommandResult input, CancellationToken cancellationToken = default) => input switch
    {
        InvalidSchedule invalid => Task.FromResult<ScheduleResult>(invalid),
        ScheduleCommand command => ExecuteOnWindowsAsync(command, cancellationToken),
    };

    private Task<ScheduleResult> ExecuteOnWindowsAsync(ScheduleCommand command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!)!;
        service.Connect();
        object folder = service.GetFolder(@"\");
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User?.Value ?? throw new InvalidOperationException("Could not identify the current Windows user.");
        return ExecuteAsync(command, folder, sid, Environment.GetEnvironmentVariable("PRICEWATCH_SQLITE_PATH"), cancellationToken);
    }

    internal async Task<ScheduleResult> ExecuteAsync(
        ScheduleCommand command, object folder, string sid, string? configuredDatabase, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var existing = GetTask(folder);
        if (command.Operation == "status")
            return Describe(existing, sid);

        var original = existing is null ? null : ReadDefinition(existing);
        if (original is not null && definition.GetMismatch(original, sid, ResolveSid) is { } reason)
            return new UnmanagedTask(reason);

        if (command.Operation == "save")
            return await SaveAsync(folder, command, original, sid, configuredDatabase, cancellationToken);
        if (existing is null)
            return new TaskNotInstalled();

        cancellationToken.ThrowIfCancellationRequested();
        dynamic task = existing;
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

    private async Task<ScheduleResult> SaveAsync(
        object folder, ScheduleCommand command, XElement? original, string sid, string? configuredDatabase,
        CancellationToken cancellationToken)
    {
        var action = original?.Element(TaskDefinition.Ns + "Actions")?.Element(TaskDefinition.Ns + "Exec");
        var dbPath = ScrapeLauncher.GetDatabasePath(root,
            string.IsNullOrEmpty(configuredDatabase) ? definition.ReadDatabasePath(action) : configuredDatabase);
        if (!File.Exists(dbPath))
            throw new FileNotFoundException($"SQLite database not found: {dbPath}", dbPath);

        await checkWorker(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        // Avoid overwriting changes made while the worker preflight was running.
        var current = GetTask(folder);
        if (!XNode.DeepEquals(original, current is null ? null : ReadDefinition(current)))
            return new ScheduleChanged();

        var ns = TaskDefinition.Ns;
        var enabled = (bool?)original?.Element(ns + "Settings")?.Element(ns + "Enabled") ?? true;
        var xml = definition.Create(command, sid, dbPath, enabled).ToString(SaveOptions.DisableFormatting);
        cancellationToken.ThrowIfCancellationRequested();
        ((dynamic)folder).RegisterTask(TaskDefinition.Name, xml, original is not null ? UpdateTask : CreateTask,
            sid, null, InteractiveToken, null);

        var status = Describe(GetTask(folder), sid);
        if (!status.Installed)
            return new TaskNotInstalled();
        if (status.MismatchReason is { } reason)
            return new UnmanagedTask(reason);
        return status;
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
