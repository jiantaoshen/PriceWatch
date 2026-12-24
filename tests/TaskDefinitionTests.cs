using System.Xml.Linq;

namespace PriceWatch.Scheduler.Tests;

public sealed class TaskDefinitionTests : IDisposable
{
    private const string Owner = "S-1-5-21-1-2-3-1000";
    private static readonly XNamespace Ns = TaskDefinition.Ns;
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("pricewatch schedule ");
    private readonly TaskDefinition task;
    private readonly string executable;
    private readonly string database;
    private readonly XElement definition;
    private readonly XElement action;

    public TaskDefinitionTests()
    {
        executable = Path.Combine(root.FullName, "backend", "Api", "bin", "Release", "net11.0", "ScheduleManager.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        File.Create(executable).Dispose();
        database = Path.Combine(root.FullName, "My prices & offers.sqlite3");
        task = new TaskDefinition(root.FullName);
        var command = Assert.IsType<ScheduleCommand>(ScheduleCommand.Parse(["save", "09:00", "daily", "Monday"]).Value);
        definition = task.Create(command, Owner, database, false);
        action = definition.Element(Ns + "Actions")!.Element(Ns + "Exec")!;
    }

    [Fact]
    public void Create_UsesCurrentExecutableAndOneQuotedDatabasePath()
    {
        Assert.Equal(executable, (string?)action.Element(Ns + "Command"));
        Assert.Equal(root.FullName, (string?)action.Element(Ns + "WorkingDirectory"));
        Assert.Equal($"launch-scrape \"{database}\"", (string?)action.Element(Ns + "Arguments"));
        Assert.Equal(database, task.ReadDatabasePath(action));
        Assert.Null(task.GetMismatch(definition, Owner, user => user));
        Assert.Equal(false, (bool?)definition.Element(Ns + "Settings")?.Element(Ns + "Enabled"));
        var (frequency, at, days) = TaskDefinition.ReadSchedule(definition);
        Assert.Equal("daily", frequency);
        Assert.Equal("09:00", at);
        Assert.Empty(days);
    }

    [Theory]
    [InlineData(@"backend\Api\bin\Release\net10.0\ScheduleManager.exe")]
    [InlineData(@"scheduler\bin\Release\net10.0\ScheduleManager.exe")]
    [InlineData(@"other\ScheduleManager.exe")]
    public void DifferentLauncherIsNotManaged(string relativePath)
    {
        action.SetElementValue(Ns + "Command", Path.Combine(root.FullName, relativePath));
        Assert.Null(task.ReadDatabasePath(action));
        Assert.NotNull(task.GetMismatch(definition, Owner, user => user));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("launch-scrape")]
    [InlineData("launch-scrape \"\"")]
    [InlineData("launch-scrape \"data\\relative.sqlite3\"")]
    [InlineData("launch-scrape C:\\data\\file.sqlite3")]
    [InlineData("launch-scrape \"C:\\helper.exe\" \"C:\\data\\file.sqlite3\"")]
    [InlineData("launch-scrape \"C:\\data\\file.sqlite3\" --extra")]
    [InlineData("launch-scrape \"C:\\data\\file\r\n.sqlite3\"")]
    [InlineData("scrape \"C:\\data\\file.sqlite3\"")]
    public void UnexpectedArgumentsAreNotManaged(string? arguments)
    {
        action.SetElementValue(Ns + "Arguments", arguments);
        Assert.Null(task.ReadDatabasePath(action));
        Assert.NotNull(task.GetMismatch(definition, Owner, user => user));
    }

    [Fact]
    public void TaskMustHaveOneActionInThisProjectOwnedByTheCurrentUser()
    {
        Assert.NotNull(task.GetMismatch(definition, Owner, _ => "another user"));
        action.SetElementValue(Ns + "WorkingDirectory", Path.Combine(root.FullName, "other"));
        Assert.NotNull(task.GetMismatch(definition, Owner, user => user));
        action.SetElementValue(Ns + "WorkingDirectory", root.FullName);
        action.AddAfterSelf(new XElement(action));
        Assert.NotNull(task.GetMismatch(definition, Owner, user => user));
    }

    public void Dispose() => root.Delete(recursive: true);
}
