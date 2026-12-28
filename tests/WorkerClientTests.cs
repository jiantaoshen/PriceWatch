namespace PriceWatch.Scheduler.Tests;

public class WorkerClientTests
{
    [Fact]
    public void EmptyResultsAreACompletedBatch()
    {
        var result = WorkerClient.ParseResponse(0, """{"results":[]}""");
        Assert.Empty(Assert.IsType<WorkerCompleted>(result.Value).Results);
    }

    [Fact]
    public void CompletedBatchPreservesIndividualProductFailures()
    {
        var result = WorkerClient.ParseResponse(0, """
            {"results":[{"item_id":"item1","ok":false,"error":"Price missing"}]}
            """);
        var failure = Assert.Single(Assert.IsType<WorkerCompleted>(result.Value).Results);
        Assert.Equal("item1", failure.ItemId);
        Assert.Equal("Price missing", failure.Error);
    }

    [Theory]
    [InlineData(1, "", "exited with code 1")]
    [InlineData(1, """{"results":[],"error":"internal detail"}""", "exited with code 1")]
    [InlineData(0, """{"results":[],"error":"internal detail"}""", "reported a failure")]
    [InlineData(0, "malformed", "invalid JSON")]
    [InlineData(0, "null", "invalid response")]
    [InlineData(0, "{}", "invalid response")]
    [InlineData(0, """{"results":[null]}""", "invalid response")]
    public void ProcessAndProtocolFailuresReturnSafeBatchErrors(int exitCode, string stdout, string expected)
    {
        var result = WorkerClient.ParseResponse(exitCode, stdout);
        var error = Assert.IsType<WorkerFailed>(result.Value);
        Assert.Contains(expected, error.Message);
        Assert.DoesNotContain("internal detail", error.Message);
    }
}
