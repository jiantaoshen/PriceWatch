using System.Text;
using Microsoft.AspNetCore.Http.HttpResults;

namespace PriceWatch.Scheduler.Tests;

public sealed class ScheduleEndpointTests
{
    [Fact]
    public async Task ValidPayloadsPreserveTheOperationAndEmptyDailyWeekdays()
    {
        var run = await ReadAsync("""{"operation":"run"}""");
        Assert.Equal("run", Assert.IsType<ScheduleCommand>(run.Value).Operation);

        var save = await ReadAsync("""{"operation":"save","at":"09:15","frequency":"daily","days":[]}""");
        var command = Assert.IsType<ScheduleCommand>(save.Value);
        Assert.Equal(new TimeOnly(9, 15), command.At);
        Assert.False(command.Weekly);
        Assert.Empty(command.Days!);
    }

    [Theory]
    [InlineData("{", "Invalid JSON body.")]
    [InlineData("[]", "Invalid payload.")]
    [InlineData("""{"operation":"status"}""", "Unknown scheduler operation.")]
    [InlineData("""{"operation":"run","extra":1}""", "Unsupported scheduler setting.")]
    [InlineData("""{"operation":"stop","days":[]}""", "Unexpected operation parameters.")]
    [InlineData("""{"operation":"save","at":915,"frequency":"daily","days":[]}""", "Select a valid time and recurrence.")]
    [InlineData("""{"operation":"save","at":"24:00","frequency":"daily","days":[]}""", "Select a valid time and recurrence.")]
    [InlineData("""{"operation":"save","at":"09:15","frequency":"daily"}""", "Choose valid weekdays.")]
    [InlineData("""{"operation":"save","at":"09:15","frequency":"daily","days":[1]}""", "Choose valid weekdays.")]
    [InlineData("""{"operation":"save","at":"09:15","frequency":"weekly","days":[]}""", "Choose valid weekdays.")]
    [InlineData("""{"operation":"save","at":"09:15","frequency":"weekly","days":["Monday,Friday"]}""", "Choose valid weekdays.")]
    public async Task InvalidPayloadsReturnBadRequestWithDetails(string json, string detail)
    {
        var command = await ReadAsync(json);
        AssertProblem(Assert.IsType<InvalidSchedule>(command.Value), 400, detail);
    }

    [Fact]
    public void MissingTaskAndConflictsPreserveTheirErrorMessages()
    {
        var missing = new TaskNotInstalled();
        var unmanaged = new UnmanagedTask("Different owner.");
        var changed = new ScheduleChanged();
        AssertProblem(missing, 404, missing.Message);
        AssertProblem(unmanaged, 409, unmanaged.Message);
        AssertProblem(changed, 409, changed.Message);
    }

    [Fact]
    public void StatusIsReturnedDirectlyAsJson()
    {
        var status = new TaskStatus(false, false);
        var response = Assert.IsType<JsonHttpResult<TaskStatus>>(LocalApi.ScheduleResponse(status));
        Assert.Same(status, response.Value);
    }

    private static async Task<ScheduleCommandResult> ReadAsync(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return await LocalApi.ReadScheduleCommandAsync(stream, TestContext.Current.CancellationToken);
    }

    private static void AssertProblem(ScheduleResult result, int statusCode, string detail)
    {
        var response = Assert.IsType<ProblemHttpResult>(LocalApi.ScheduleResponse(result));
        Assert.Equal(statusCode, response.ProblemDetails.Status);
        Assert.Equal(detail, response.ProblemDetails.Detail);
    }
}
