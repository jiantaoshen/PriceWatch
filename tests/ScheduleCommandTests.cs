namespace PriceWatch.Scheduler.Tests;

public sealed class ScheduleCommandTests
{
    [Theory]
    [InlineData("status")]
    [InlineData("run")]
    [InlineData("stop")]
    [InlineData("enable")]
    [InlineData("disable")]
    [InlineData("remove")]
    public void Parse_AcceptsStandaloneOperations(string operation)
    {
        var command = Assert.IsType<ScheduleCommand>(ScheduleCommand.Parse([operation]).Value);
        Assert.Equal(operation, command.Operation);
    }

    [Fact]
    public void Parse_ReadsWeeklyTimeAndWeekdays()
    {
        var result = ScheduleCommand.Parse(["save", "09:30", "weekly", "Monday,Friday"]);
        var command = Assert.IsType<ScheduleCommand>(result.Value);
        Assert.Equal("save", command.Operation);
        Assert.Equal(new TimeOnly(9, 30), command.At);
        Assert.True(command.Weekly);
        Assert.Equal(new[] { "Monday", "Friday" }, command.Days);
    }

    [Theory]
    [InlineData("00:00", 0, 0)]
    [InlineData("23:59", 23, 59)]
    public void Parse_AcceptsTheFirstAndLastMinuteOfTheDay(string at, int hour, int minute)
    {
        var result = ScheduleCommand.Parse(["save", at, "daily", "Monday"]);
        Assert.Equal(new TimeOnly(hour, minute), Assert.IsType<ScheduleCommand>(result.Value).At);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("run", "extra")]
    [InlineData("save", "09:00", "daily")]
    public void Parse_RejectsUnknownOrIncompleteCommands(params string[] args)
    {
        var error = Assert.IsType<InvalidSchedule>(ScheduleCommand.Parse(args).Value);
        Assert.Equal("Expected status, run, stop, enable, disable, remove, or save HH:mm daily|weekly days.", error.Message);
    }

    [Theory]
    [InlineData("daily", "")]
    [InlineData("daily", "Sunday,Sunday")]
    [InlineData("weekly", "Monday,")]
    [InlineData("weekly", "monday")]
    [InlineData("weekly", "Monday,Friday,Monday")]
    public void Parse_RejectsEmptyInvalidOrRepeatedWeekdays(string frequency, string days)
    {
        var result = ScheduleCommand.Parse(["save", "09:00", frequency, days]);
        Assert.Equal("Choose valid weekdays.", Assert.IsType<InvalidSchedule>(result.Value).Message);
    }

    [Theory]
    [InlineData(null, "daily")]
    [InlineData("24:00", "weekly")]
    [InlineData("9:00", "daily")]
    [InlineData("09:00", null)]
    [InlineData("09:00", "monthly")]
    public void Save_RejectsInvalidTimeOrRecurrence(string? at, string? frequency)
    {
        var result = ScheduleCommand.Save(at, frequency, ["Monday"]);
        Assert.Equal("Select a valid time and recurrence.", Assert.IsType<InvalidSchedule>(result.Value).Message);
    }

    [Fact]
    public void Save_OnlyDailySchedulesAllowAnEmptyWeekdayList()
    {
        var daily = Assert.IsType<ScheduleCommand>(ScheduleCommand.Save("09:00", "daily", []).Value);
        Assert.False(daily.Weekly);
        Assert.Empty(daily.Days!);

        var weekly = ScheduleCommand.Save("09:00", "weekly", []);
        Assert.Equal("Choose valid weekdays.", Assert.IsType<InvalidSchedule>(weekly.Value).Message);
    }
}
