using System.Globalization;

namespace PriceWatch.Scheduler;

internal sealed record ScheduleCommand(
    string Operation, TimeOnly At = default, bool Weekly = false, string[]? Days = null)
{
    internal static readonly string[] Weekdays = Enum.GetNames<DayOfWeek>();

    public static ScheduleCommand Parse(string[] args)
    {
        if (args is [("status" or "run" or "stop" or "enable" or "disable" or "remove")])
            return new(args[0]);
        if (args.Length != 4 || args[0] != "save")
            throw new ArgumentException("Expected status, run, stop, enable, disable, remove, or save HH:mm daily|weekly days.");
        if (!TimeOnly.TryParseExact(args[1], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)
            || args[2] is not ("daily" or "weekly"))
            throw new ArgumentException("Select a valid time and recurrence.");

        var days = args[3].Split(',');
        if (days.Length > 7 || days.Distinct().Count() != days.Length || days.Any(day => !Weekdays.Contains(day)))
            throw new ArgumentException("Choose valid weekdays.");
        return new("save", at, args[2] == "weekly", days);
    }
}
