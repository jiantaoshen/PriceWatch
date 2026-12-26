using System.Globalization;

namespace PriceWatch.Scheduler;

internal union ScheduleCommandResult(ScheduleCommand, InvalidSchedule);

internal sealed record ScheduleCommand(
    string Operation, TimeOnly At = default, bool Weekly = false, string[]? Days = null)
{
    internal static readonly string[] Weekdays = Enum.GetNames<DayOfWeek>();

    public static ScheduleCommandResult Parse(string[] args) => args switch
    {
        ["status" or "run" or "stop" or "enable" or "disable" or "remove"] => new ScheduleCommand(args[0]),
        ["save", var at, var frequency, var days] => Save(at, frequency, days.Split(',')),
        _ => new InvalidSchedule("Expected status, run, stop, enable, disable, remove, or save HH:mm daily|weekly days."),
    };

    public static ScheduleCommandResult Save(string? at, string? frequency, string[] days)
    {
        // A daily wall-clock time must round-trip without normalizing 24:00 to 00:00.
        if (!TimeOnly.TryParseExact(at, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            || at != time.ToString("HH:mm", CultureInfo.InvariantCulture)
            || frequency is not ("daily" or "weekly"))
            return new InvalidSchedule("Select a valid time and recurrence.");

        var weekly = frequency == "weekly";
        if ((weekly && days.Length == 0) || days.Length > Weekdays.Length
            || days.Distinct().Count() != days.Length || days.Any(day => !Weekdays.Contains(day)))
            return new InvalidSchedule("Choose valid weekdays.");

        return new ScheduleCommand("save", time, weekly, days);
    }
}
