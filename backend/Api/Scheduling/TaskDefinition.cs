using System.Globalization;
using System.Xml.Linq;

namespace PriceWatch.Scheduler;

internal sealed class TaskDefinition(string root)
{
    internal const string Name = "PriceWatchLocalScraper";
    internal static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    private readonly string launcher = Path.Combine(root, "backend", "Api", "bin", "Release", "net11.0", "ScheduleManager.exe");
    private const string LauncherPrefix = ScrapeLauncher.Command + " ";

    public XElement Create(ScheduleCommand command, string ownerSid, string databasePath, bool enabled)
    {
        if (!File.Exists(launcher))
            throw new FileNotFoundException("The PriceWatch task launcher is missing.", launcher);
        if (!ScrapeLauncher.IsDatabasePath(databasePath))
            throw new ArgumentException("Expected an absolute database path.", nameof(databasePath));
        var startBoundary = DateOnly.FromDateTime(DateTime.Today).ToDateTime(command.At)
            .ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);

        var recurrence = command.Weekly
            ? Node("ScheduleByWeek", Node("WeeksInterval", 1),
                Node("DaysOfWeek", ScheduleCommand.Weekdays.Where(command.Days!.Contains).Select(day => Node(day))))
            : Node("ScheduleByDay", Node("DaysInterval", 1));
        return Node("Task",
            new XAttribute("version", "1.2"),
            Node("RegistrationInfo", Node("Description", "PriceWatch local scraper - managed in the Schedule tab")),
            Node("Triggers", Node("CalendarTrigger", Node("StartBoundary", startBoundary), recurrence)),
            Node("Principals", Node("Principal", new XAttribute("id", "Author"),
                Node("UserId", ownerSid), Node("LogonType", "InteractiveToken"), Node("RunLevel", "LeastPrivilege"))),
            Node("Settings", Node("MultipleInstancesPolicy", "IgnoreNew"),
                Node("StartWhenAvailable", true), Node("ExecutionTimeLimit", "PT2H"), Node("Enabled", enabled)),
            Node("Actions", new XAttribute("Context", "Author"), Node("Exec",
                Node("Command", launcher), Node("WorkingDirectory", root),
                Node("Arguments", $"{LauncherPrefix}\"{databasePath}\""))));
    }

    public string? GetMismatch(XElement task, string ownerSid, Func<string, string?> resolveSid)
    {
        var actions = task.Element(Ns + "Actions")?.Elements().ToArray() ?? [];
        if (actions.Length != 1 || actions[0].Name != Ns + "Exec")
            return "The task must have exactly one executable action.";
        var action = actions[0];
        if (!SamePath((string?)action.Element(Ns + "WorkingDirectory"), root))
            return "The task working directory differs from this copy of PriceWatch.";
        if (ReadDatabasePath(action) is null)
            return "The task must use this copy's .NET 11 ScheduleManager.exe with launch-scrape and one absolute database path.";

        var principals = task.Element(Ns + "Principals")?.Elements(Ns + "Principal").ToArray() ?? [];
        if (principals.Length != 1)
            return "The task must have exactly one Windows principal.";
        var principal = principals[0];
        var user = (string?)principal.Element(Ns + "UserId");
        if (string.IsNullOrWhiteSpace(user) || !string.Equals(resolveSid(user), ownerSid, StringComparison.OrdinalIgnoreCase))
            return "The task Windows account differs from the account running PriceWatch.";
        if ((string?)principal.Element(Ns + "RunLevel") is not (null or "LeastPrivilege"))
            return "The task must use the least-privilege run level.";
        if ((string?)principal.Element(Ns + "LogonType") != "InteractiveToken")
            return "The task must use the interactive Windows logon type.";
        return null;
    }

    public string? ReadDatabasePath(XElement? action)
    {
        if (action is null || !SamePath((string?)action.Element(Ns + "Command"), launcher))
            return null;

        var arguments = (string?)action.Element(Ns + "Arguments") ?? "";
        if (!arguments.StartsWith(LauncherPrefix, StringComparison.Ordinal) ||
            arguments[LauncherPrefix.Length..] is not ['"', .. var path, '"'])
            return null;
        return ScrapeLauncher.IsDatabasePath(path) ? path : null;
    }

    internal static (string? Frequency, string? At, string[] Days) ReadSchedule(XElement task)
    {
        var trigger = task.Element(Ns + "Triggers")?.Elements()
            .FirstOrDefault(element => (bool?)element.Element(Ns + "Enabled") != false);
        var at = DateTime.TryParse((string?)trigger?.Element(Ns + "StartBoundary"), CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind, out var boundary) ? boundary.ToString("HH:mm", CultureInfo.InvariantCulture) : null;
        if (trigger?.Element(Ns + "ScheduleByDay") is not null)
            return ("daily", at, []);
        var week = trigger?.Element(Ns + "ScheduleByWeek");
        if (week is not null)
        {
            var days = week.Element(Ns + "DaysOfWeek");
            return ("weekly", at, ScheduleCommand.Weekdays.Where(day => days?.Element(Ns + day) is not null).ToArray());
        }
        return (null, at, []);
    }

    private static XElement Node(string name, params object[] content) => new(Ns + name, content);

    private static bool SamePath(string? actual, string expected)
    {
        if (string.IsNullOrWhiteSpace(actual) || !Path.IsPathFullyQualified(actual))
            return false;
        try
        {
            return string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(actual)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(expected)), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException)
        {
            return false;
        }
    }
}
