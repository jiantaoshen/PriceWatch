namespace PriceWatch.Scheduler;

internal union ScheduleResult(TaskStatus, InvalidSchedule, TaskNotInstalled, UnmanagedTask, ScheduleChanged);

internal sealed record TaskStatus(
    bool Installed, bool Managed, string? MismatchReason = null, string? State = null,
    string? NextRun = null, string? LastRun = null, uint? LastResult = null,
    string? Frequency = null, string? At = null, string[]? Days = null);

internal abstract record ScheduleError(string Message);

internal sealed record InvalidSchedule(string Message) : ScheduleError(Message);

internal sealed record TaskNotInstalled() : ScheduleError("Task not installed. Save a schedule first.");

internal sealed record UnmanagedTask(string Reason) : ScheduleError($"Cannot control the existing task. {Reason}");

internal sealed record ScheduleChanged() : ScheduleError("The schedule changed during setup. Refresh and save again.");
