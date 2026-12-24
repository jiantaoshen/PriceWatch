using System.Runtime.InteropServices;
using System.Text.Json;

namespace PriceWatch.Scheduler.Tests;

public sealed class CommandLineTests
{
    [Fact]
    public void SuccessfulStatusWritesCamelCaseJsonWithoutAUnionWrapper()
    {
        using var output = new StringWriter();
        using var errors = new StringWriter();
        var cli = new CommandLine(output, errors);

        Assert.Equal(0, cli.Write(new TaskStatus(true, false, "Different account.")));
        Assert.Empty(errors.ToString());
        using var json = JsonDocument.Parse(output.ToString());
        Assert.True(json.RootElement.GetProperty("installed").GetBoolean());
        Assert.Equal("Different account.", json.RootElement.GetProperty("mismatchReason").GetString());
    }

    [Fact]
    public void BusinessFailuresWriteOnlyTheMessageToStandardError()
    {
        using var output = new StringWriter();
        using var errors = new StringWriter();
        var cli = new CommandLine(output, errors);
        ScheduleResult[] failures = [new InvalidSchedule("Invalid time."), new TaskNotInstalled(),
            new UnmanagedTask("Different account."), new ScheduleChanged()];

        foreach (var failure in failures)
        {
            Assert.Equal(1, cli.Write(failure));
            Assert.Empty(output.ToString());
            Assert.Equal(Assert.IsAssignableFrom<ScheduleError>(failure.Value).Message, errors.ToString().Trim());
            errors.GetStringBuilder().Clear();
        }
    }

    [Fact]
    public void ExceptionFilterPreservesWindowsErrorCodesAndLetsUnexpectedBugsPropagate()
    {
        var denied = new COMException("Access denied.", unchecked((int)0x80070005));
        Assert.Equal("Windows Task Scheduler failed (0x80070005): Access denied.", CommandLine.DescribeFailure(denied));
        Assert.Equal("Missing file.", CommandLine.DescribeFailure(new FileNotFoundException("Missing file.")));
        Assert.Null(CommandLine.DescribeFailure(new NullReferenceException()));
    }
}
