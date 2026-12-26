using System.Runtime.InteropServices;
using System.Xml;
using System.Xml.Linq;

namespace PriceWatch.Scheduler.Tests;

public sealed class ScheduleManagerTests : IDisposable
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private const string Owner = "S-1-5-21-1-2-3-1000";
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("pricewatch-schedule-");
    private readonly TaskFolder folder = new();
    private readonly string database;
    private readonly ScheduleManager manager;

    public ScheduleManagerTests()
    {
        database = Path.Combine(root.FullName, "test.sqlite3");
        File.Create(database).Dispose();
        var bin = root.CreateSubdirectory(Path.Combine("backend", "Api", "bin", "Release", "net11.0"));
        File.Create(Path.Combine(bin.FullName, "ScheduleManager.exe")).Dispose();
        manager = new ScheduleManager(root.FullName, _ => Task.CompletedTask);
    }

    [Fact]
    public async Task InvalidCommandReturnsBeforeConnectingToWindows()
    {
        var result = await manager.ExecuteAsync(ScheduleCommand.Parse(["save", "bad", "daily", "Friday"]), Token);
        Assert.IsType<InvalidSchedule>(result.Value);
    }

    [Fact]
    public async Task StatusReportsMissingOrUnmanagedTasksWithoutFailing()
    {
        var missing = await ExecuteAsync("status");
        Assert.Equal(new TaskStatus(false, false), Assert.IsType<TaskStatus>(missing.Value));

        folder.Task = new RegisteredTask("<Task/>");
        var result = await ExecuteAsync("status");
        var status = Assert.IsType<TaskStatus>(result.Value);
        Assert.True(status.Installed);
        Assert.False(status.Managed);
        Assert.NotEmpty(status.MismatchReason!);
    }

    [Theory]
    [InlineData("run")]
    [InlineData("stop")]
    [InlineData("enable")]
    [InlineData("disable")]
    [InlineData("remove")]
    public async Task ControlRequiresAnInstalledTask(string operation)
    {
        var result = await ExecuteAsync(operation);
        Assert.IsType<TaskNotInstalled>(result.Value);
    }

    [Theory]
    [InlineData("save")]
    [InlineData("run")]
    [InlineData("stop")]
    [InlineData("enable")]
    [InlineData("disable")]
    [InlineData("remove")]
    public async Task DifferentOwnerBlocksChangesAndReportsTheReason(string operation)
    {
        folder.Task = MakeTask("S-1-5-21-1-2-3-1001");
        var result = await ExecuteAsync(operation);
        Assert.Contains("Windows account", Assert.IsType<UnmanagedTask>(result.Value).Reason);
        Assert.Null(folder.RegistrationFlags);
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 4)]
    public async Task SaveCreatesOrUpdatesAndReadsBackTheRegisteredTask(bool installed, int expectedFlags)
    {
        if (installed)
            folder.Task = MakeTask(Owner);
        var save = new ScheduleCommand("save", new TimeOnly(7, 45), true, ["Friday"]);
        var result = await manager.ExecuteAsync(save, folder, Owner, installed ? null : database, Token);
        var status = Assert.IsType<TaskStatus>(result.Value);
        Assert.True(status.Managed);
        Assert.Equal("07:45", status.At);
        Assert.Equal("weekly", status.Frequency);
        Assert.Equal(new[] { "Friday" }, status.Days);
        Assert.Equal(expectedFlags, folder.RegistrationFlags);
        var xml = XElement.Parse(folder.Task!.Xml);
        Assert.Equal(!installed, (bool?)xml.Element(TaskDefinition.Ns + "Settings")?.Element(TaskDefinition.Ns + "Enabled"));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task SaveDoesNotOverwriteConcurrentCreationRemovalOrEdit(bool before, bool after)
    {
        if (before)
            folder.Task = MakeTask(Owner);
        var changing = new ScheduleManager(root.FullName, _ =>
        {
            folder.Task = after ? MakeTask(Owner, enabled: true) : null;
            return Task.CompletedTask;
        });

        var result = await changing.ExecuteAsync(new("save"), folder, Owner, database, Token);
        Assert.IsType<ScheduleChanged>(result.Value);
        Assert.Null(folder.RegistrationFlags);
    }

    [Fact]
    public async Task CancellationDuringWorkerCheckPreventsRegistration()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var saving = new ScheduleManager(root.FullName, token =>
        {
            Assert.Equal(cancellation.Token, token);
            return cancellation.CancelAsync();
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            saving.ExecuteAsync(new("save"), folder, Owner, database, cancellation.Token));
        Assert.Null(folder.RegistrationFlags);
    }

    [Fact]
    public async Task CancelledPreflightDoesNotStartTheWorker()
    {
        var worker = new WorkerClient(root.FullName);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker.CheckAsync(new CancellationToken(true)));
    }

    [Fact]
    public async Task OnlyTheMissingTaskComErrorIsTranslated()
    {
        folder.Failure = new COMException("Missing", unchecked((int)0x80070002));
        var missing = await ExecuteAsync("stop");
        Assert.IsType<TaskNotInstalled>(missing.Value);

        folder.Failure = new COMException("Access denied", unchecked((int)0x80070005));
        var failure = await Assert.ThrowsAsync<COMException>(() => ExecuteAsync("stop"));
        Assert.Same(folder.Failure, failure);
    }

    [Fact]
    public async Task InvalidTaskXmlRemainsASystemException()
    {
        folder.Task = new RegisteredTask("<Task");
        await Assert.ThrowsAsync<XmlException>(() => ExecuteAsync("remove"));
    }

    [Fact]
    public async Task MissingDatabaseAndFailedWorkerRemainExceptionsAndPreventRegistration()
    {
        var workerError = new InvalidOperationException("Worker unavailable.");
        var failing = new ScheduleManager(root.FullName, _ => Task.FromException(workerError));
        var missing = await Assert.ThrowsAsync<FileNotFoundException>(
            () => failing.ExecuteAsync(new("save"), folder, Owner, null, Token));
        Assert.Equal(ScrapeLauncher.GetDatabasePath(root.FullName, null), missing.FileName);
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => failing.ExecuteAsync(new("save"), folder, Owner, database, Token));
        Assert.Same(workerError, failure);
        Assert.Null(folder.RegistrationFlags);
    }

    private Task<ScheduleResult> ExecuteAsync(string operation) =>
        manager.ExecuteAsync(new(operation), folder, Owner, database, Token);

    private RegisteredTask MakeTask(string sid, bool enabled = false) =>
        new(new TaskDefinition(root.FullName).Create(new("save"), sid, database, enabled).ToString());

    public void Dispose() => root.Delete(recursive: true);

    // Stand in for the late-bound Windows Task Scheduler objects without touching real tasks.
    public sealed class TaskFolder
    {
        public RegisteredTask? Task { get; set; }
        public COMException? Failure { get; set; }
        public int? RegistrationFlags { get; private set; }

        public RegisteredTask GetTask(string name)
        {
            Assert.Equal(TaskDefinition.Name, name);
            if (Failure is not null) throw Failure;
            return Task ?? throw new FileNotFoundException();
        }

        public void RegisterTask(string name, string xml, int flags, string sid, object? password, int logon, object? security)
        {
            Assert.Equal(TaskDefinition.Name, name);
            Assert.Equal(Owner, sid);
            Assert.Equal(3, logon);
            RegistrationFlags = flags;
            Task = new RegisteredTask(xml);
        }
    }

    public sealed record RegisteredTask(string Xml)
    {
        public int State => 3;
        public DateTime NextRunTime => default;
        public DateTime LastRunTime => default;
        public int LastTaskResult => 0;
    }
}
