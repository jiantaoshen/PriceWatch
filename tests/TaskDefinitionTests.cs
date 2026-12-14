using System.Xml.Linq;

namespace PriceWatch.Scheduler.Tests;

public class TaskDefinitionTests
{
    [Fact]
    public void LegacyPythonArgumentIsStillRecognizedAndNewActionOnlyStoresDatabase()
    {
        using var fixture = new TestDatabase();
        var root = Path.GetDirectoryName(fixture.Path)!;
        var executable = Path.Combine(root, "backend", "Api", "bin", "Release", "net11.0", "ScheduleManager.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        File.Create(executable).Dispose();
        var task = new TaskDefinition(root);
        const string sid = "S-1-5-21-1-2-3-1000";
        var definition = task.Create(ScheduleCommand.Parse(["save", "09:00", "daily", "Monday"]), sid, fixture.Path, false);
        var ns = TaskDefinition.Ns;
        var action = definition.Element(ns + "Actions")!.Element(ns + "Exec")!;
        Assert.Equal($"launch-scrape \"{fixture.Path}\"", (string?)action.Element(ns + "Arguments"));
        Assert.False(task.ReadLaunch(action)!.RequiresLaunchUpdate);
        Assert.Null(task.GetMismatch(definition, sid, user => user));
        Assert.Equal(false, (bool?)definition.Element(ns + "Settings")?.Element(ns + "Enabled"));

        var python = Path.Combine(root, "old python.exe");
        action.SetElementValue(ns + "Arguments", $"launch-scrape \"{python}\" \"{fixture.Path}\"");
        Assert.Equal(fixture.Path, task.ReadLaunch(action)?.DatabasePath);
        Assert.Null(task.GetMismatch(definition, sid, user => user));
        action.SetElementValue(ns + "Command", Path.Combine(root, "backend", "Api", "bin", "Release", "net10.0", "ScheduleManager.exe"));
        Assert.Equal(fixture.Path, task.ReadLaunch(action)?.DatabasePath);
        Assert.True(task.ReadLaunch(action)!.RequiresLaunchUpdate);
        Assert.Null(task.GetMismatch(definition, sid, user => user));
        action.SetElementValue(ns + "Command", Path.Combine(root, "scheduler", "bin", "Release", "net10.0", "ScheduleManager.exe"));
        Assert.Equal(fixture.Path, task.ReadLaunch(action)?.DatabasePath);
        Assert.True(task.ReadLaunch(action)!.RequiresLaunchUpdate);
        Assert.Null(task.GetMismatch(definition, sid, user => user));
        action.SetElementValue(ns + "Command", Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"));
        var legacy = Path.Combine(root, "scripts", "run-scraper.ps1");
        action.SetElementValue(ns + "Arguments", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{legacy}\" -PythonPath \"{python}\"");
        Assert.NotNull(task.ReadLaunch(action));
        Assert.Null(task.ReadLaunch(action)!.DatabasePath);
        Assert.True(task.ReadLaunch(action)!.RequiresLaunchUpdate);
        Assert.Null(task.GetMismatch(definition, sid, user => user));
        action.AddAfterSelf(new XElement(action));
        Assert.NotNull(task.GetMismatch(definition, sid, user => user));
    }
}
