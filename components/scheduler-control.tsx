import { useCallback, useEffect, useRef, useState } from "react";
import type { ReactNode } from "react";
import { Button, ButtonRow } from "./ui/button";
import { Card } from "./ui/card";
import { Alert } from "./ui/feedback";
import { Input, Select } from "./ui/input";
import { MutedText, SectionTitle } from "./ui/typography";

type TaskStatus = {
  installed: boolean;
  managed: boolean;
  mismatchReason?: string | null;
  requiresLaunchUpdate?: boolean;
  state?: string;
  nextRun?: string | null;
  lastRun?: string | null;
  lastResult?: number | null;
  frequency?: "daily" | "weekly" | null;
  at?: string | null;
  days?: string[];
};

type Operation = "save" | "run" | "stop" | "enable" | "disable" | "remove";
type TaskResponse = TaskStatus & { error?: string };
type ScheduleSettings = {
  at: string;
  frequency: "daily" | "weekly";
  days: string[];
};

const weekdays = [
  { name: "Monday", short: "Mon" },
  { name: "Tuesday", short: "Tue" },
  { name: "Wednesday", short: "Wed" },
  { name: "Thursday", short: "Thu" },
  { name: "Friday", short: "Fri" },
  { name: "Saturday", short: "Sat" },
  { name: "Sunday", short: "Sun" },
];

const successMessages: Record<Operation, string> = {
  save: "Schedule saved in Windows Task Scheduler.",
  run: "Run requested. Check Scrape runs for the actual result.",
  stop: "Stop requested.",
  enable: "Automatic runs enabled.",
  disable: "Automatic runs disabled.",
  remove: "Scheduled task deleted. Your data was not deleted.",
};

function readableTime(value?: string | null): string {
  if (!value) return "—";

  const date = new Date(value);
  if (Number.isNaN(date.getTime()) || date.getFullYear() < 2000) {
    return "Never";
  }

  return date.toLocaleString();
}

function TaskMetric({ label, value }: { label: string; value: ReactNode }) {
  return (
    <div className="rounded-xl border border-line bg-white p-4.5">
      <MutedText className="text-xs">{label}</MutedText>
      <p className="mt-2 text-base font-semibold text-ink break-words">{value}</p>
    </div>
  );
}

/**
 * Browser controls for the single app-owned Windows scheduled task.
 *
 * /api/scheduler supplies status and verifies task ownership before changes.
 */
export function SchedulerControl() {
  const [task, setTask] = useState<TaskStatus | null>(null);
  const [loading, setLoading] = useState(true);
  const [refreshing, setRefreshing] = useState(false);
  const [busy, setBusy] = useState<Operation | null>(null);
  const [error, setError] = useState("");
  const [statusError, setStatusError] = useState("");
  const [message, setMessage] = useState("");
  const [draft, setDraft] = useState<ScheduleSettings | null>(null);
  const schedule = draft ?? {
    at: task?.at || "09:00",
    frequency: task?.frequency ?? "daily",
    days: task?.days?.length ? task.days : ["Monday"],
  };
  const { at, frequency, days: selectedDays } = schedule;

  // A GET started before a mutation must never overwrite that mutation's result.
  const operationRevision = useRef(0);

  const refresh = useCallback(async (signal?: AbortSignal) => {
    const revision = operationRevision.current;
    setRefreshing(true);

    try {
      const response = await fetch("/api/scheduler", { cache: "no-store", signal });
      const result: TaskResponse = await response.json();

      if (signal?.aborted || revision !== operationRevision.current) return;
      if (!response.ok) {
        throw new Error(result.error || "Task status unavailable");
      }

      setTask(result);
      setStatusError("");
    } catch (cause) {
      if (!signal?.aborted && revision === operationRevision.current) {
        setStatusError(
          cause instanceof Error ? cause.message : "Task status unavailable",
        );
      }
    } finally {
      if (!signal?.aborted) {
        setLoading(false);
        setRefreshing(false);
      }
    }
  }, []);

  useEffect(() => {
    const request = new AbortController();
    void refresh(request.signal);
    return () => request.abort();
  }, [refresh]);

  function editSchedule(changes: Partial<ScheduleSettings>) {
    setDraft({ ...schedule, ...changes });
  }

  async function operate(operation: Operation) {
    if (busy) return;

    if (
      operation === "remove" &&
      !window.confirm(
        "Delete the PriceWatch scheduled task? The SQLite data and scrape history will stay intact.",
      )
    ) {
      return;
    }

    if (
      operation === "stop" &&
      !window.confirm(
        "Stop the currently running scraper? The current scrape might be incomplete.",
      )
    ) {
      return;
    }

    if (operation === "save" && frequency === "weekly" && selectedDays.length === 0) {
      setError("Please select at least one day for a weekly schedule.");
      return;
    }

    operationRevision.current += 1;
    setBusy(operation);
    setMessage("");
    setError("");

    try {
      const body =
        operation === "save"
          ? {
              operation,
              at,
              frequency,
              days: frequency === "weekly" ? selectedDays : [],
            }
          : { operation };

      const response = await fetch("/api/scheduler", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "same-origin",
        cache: "no-store",
        body: JSON.stringify(body),
      });
      const result: TaskResponse = await response.json();

      if (!response.ok) {
        throw new Error(result.error || "Scheduler operation failed");
      }
      if (operation === "save" && (!result.installed || !result.managed)) {
        throw new Error(
          `Windows registered the task, but its ownership check failed: ${result.mismatchReason || "Unknown mismatch"}`,
        );
      }

      setTask(result);
      setStatusError("");

      if (operation === "save") setDraft(null);

      setMessage(successMessages[operation]);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Scheduler operation failed");
    } finally {
      setBusy(null);
    }
  }

  const installed = task?.installed ?? false;
  const managed = installed && task?.managed;
  const running = task?.state === "Running";
  const disabled = task?.state === "Disabled";
  const locked = Boolean(busy) || loading;
  const scheduleLocked = (installed && !managed) || locked;
  const chosenDays = new Set(selectedDays);

  return (
    <>
      <Card variant="panel" render={<section />}>
        <div className="mb-5 flex flex-wrap items-start justify-between gap-4">
          <div>
            <SectionTitle>Windows Task Scheduler</SectionTitle>
            <MutedText className="max-w-3xl leading-6">
              Manage the PriceWatch scheduled task here. The scraper works even
              when this website is closed.
            </MutedText>
          </div>
          <Button
            type="button"
            variant="secondary-outline"
            size="compact"
            disabled={locked || refreshing}
            onClick={() => void refresh()}
          >
            {refreshing ? "Refreshing…" : "Refresh"}
          </Button>
        </div>

        <div className="mb-6 grid grid-cols-1 gap-3.5 sm:grid-cols-2 xl:grid-cols-4">
          <TaskMetric
            label="Task status"
            value={
              loading
                ? "Checking…"
                : !installed
                  ? "Not installed"
                  : task?.state || "Unknown"
            }
          />
          <TaskMetric label="Next automatic run" value={readableTime(task?.nextRun)} />
          <TaskMetric label="Previous launch" value={readableTime(task?.lastRun)} />
          <TaskMetric
            label="Last task exit code"
            value={installed ? (task?.lastResult ?? "—") : "—"}
          />
        </div>

        {installed && !managed && (
          <Alert variant="error" className="mt-4" render={<p role="alert" />}>
            This Windows task does not match the PriceWatch configuration. For
            safety it cannot be modified from this page.
            {task?.mismatchReason && <> Reason: {task.mismatchReason}</>}
          </Alert>
        )}
        {managed && task?.requiresLaunchUpdate && (
          <Alert className="mt-4" render={<p role="status" />}>
            Select Save schedule to update the existing Windows task to use the current PriceWatch launcher.
          </Alert>
        )}

        <ButtonRow className="mt-4">
          <Button
            type="button"
            variant="brand"
            size="compact"
            disabled={!managed || disabled || running || locked || task?.requiresLaunchUpdate}
            onClick={() => void operate("run")}
          >
            {busy === "run" ? "Starting…" : running ? "Scraping…" : "Run now"}
          </Button>
          <Button
            type="button"
            variant="secondary-outline"
            size="compact"
            disabled={!managed || !running || locked}
            onClick={() => void operate("stop")}
          >
            Stop current run
          </Button>
          {installed && (
            <Button
              type="button"
              variant="secondary-outline"
              size="compact"
              disabled={!managed || locked || (disabled && task?.requiresLaunchUpdate)}
              onClick={() => void operate(disabled ? "enable" : "disable")}
            >
              {disabled ? "Enable schedule" : "Disable schedule"}
            </Button>
          )}
        </ButtonRow>

        {message && (!installed || managed) && (
          <Alert variant="success" className="mt-4" render={<p role="status" />}>
            {message}
          </Alert>
        )}
        {(error || statusError) && (
          <Alert variant="error" className="mt-4" render={<p role="alert" />}>
            {error || statusError}
          </Alert>
        )}

        <MutedText size="xs" className="mt-4">
          Running or stopping a task sends a request to Windows; check Scrape
          runs for scraper results. Select Refresh for the latest task status.
        </MutedText>
      </Card>

      <Card variant="panel" render={<section />}>
        <SectionTitle>
          {installed ? "Edit automatic schedule" : "Create automatic schedule"}
        </SectionTitle>
        <MutedText className="mb-5 max-w-3xl leading-6">
          Runs as your current Windows user while signed in. Save will register
          or update only this app&apos;s task, without a command prompt.
        </MutedText>

        <form
          className="flex flex-col gap-3"
          onSubmit={(event) => {
            event.preventDefault();
            void operate("save");
          }}
        >
          <div className="grid grid-cols-1 gap-5 md:grid-cols-2">
            <label className="flex flex-col gap-2 text-[13px] font-semibold text-ink">
              Repeat
              <Select
                value={frequency}
                disabled={scheduleLocked}
                onChange={(event) =>
                  editSchedule({ frequency: event.target.value as ScheduleSettings["frequency"] })
                }
              >
                <option value="daily">Every day</option>
                <option value="weekly">Selected weekdays</option>
              </Select>
            </label>

            <label className="flex flex-col gap-2 text-[13px] font-semibold text-ink">
              Run at (Windows local time)
              <Input
                type="time"
                value={at}
                required
                disabled={scheduleLocked}
                onChange={(event) => editSchedule({ at: event.target.value })}
              />
            </label>
          </div>

          {frequency === "weekly" && (
            <fieldset
              className="rounded-lg border border-line p-3.5"
              disabled={scheduleLocked}
            >
              <legend className="px-2 text-[13px] font-semibold">
                Days of the week
              </legend>
              <div className="flex flex-wrap gap-x-5 gap-y-3">
                {weekdays.map(({ name, short }) => (
                  <label className="inline-flex items-center gap-2 text-[13px] font-semibold" key={name}>
                    <Input
                      type="checkbox"
                      checked={chosenDays.has(name)}
                      onChange={(event) => {
                        const checked = event.currentTarget.checked;
                        const days = checked
                          ? [...selectedDays, name]
                          : selectedDays.filter((value) => value !== name);
                        editSchedule({ days });
                      }}
                    />
                    {short}
                  </label>
                ))}
              </div>
            </fieldset>
          )}

          <ButtonRow className="mt-3">
            <Button
              type="submit"
              variant="brand"
              size="compact"
              disabled={
                scheduleLocked ||
                (frequency === "weekly" && selectedDays.length === 0)
              }
            >
              {busy === "save"
                ? "Saving…"
                : installed
                  ? "Save schedule"
                  : "Install schedule"}
            </Button>
            {installed && (
              <Button
                type="button"
                variant="destructive-outline"
                size="compact"
                disabled={!managed || locked}
                onClick={() => void operate("remove")}
              >
                Delete scheduled task
              </Button>
            )}
          </ButtonRow>
        </form>

        <MutedText size="xs" className="mt-5">
          Requires Windows, the .NET Playwright worker with Firefox, and an existing
          SQLite database. If permissions block registration, launch the
          website under the Windows account that should own the task.
        </MutedText>
      </Card>
    </>
  );
}
