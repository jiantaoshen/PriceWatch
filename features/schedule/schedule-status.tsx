import type { ReactNode } from "react";
import { isDemo } from "@/lib/mode";
import { Button, ButtonRow } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Alert } from "@/components/ui/feedback";
import { MutedText, SectionTitle } from "@/components/ui/typography";
import type { ScheduleController } from "./use-schedule";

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

export function ScheduleStatus({
  task, installed, managed, running, disabled, locked, busy, loading,
  refreshing, refresh, operate, message, error,
}: ScheduleController["status"]) {
  return (
    <Card variant="panel" render={<section />}>
      <div className="mb-5 flex flex-wrap items-start justify-between gap-4">
        <div>
          <SectionTitle>Windows Task Scheduler</SectionTitle>
          <MutedText className="max-w-3xl leading-6">
            {isDemo
              ? "This status shows a sample Windows scheduled task."
              : "Manage the PriceWatch scheduled task here. The scraper works even when this website is closed."}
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
      {error && (
        <Alert variant="error" className="mt-4" render={<p role="alert" />}>
          {error}
        </Alert>
      )}

      <MutedText size="xs" className="mt-4">
        {isDemo
          ? "Task controls are available in the local Windows app."
          : "Running or stopping a task sends a request to Windows. Check Scrape runs for results, or select Refresh for the latest task status."}
      </MutedText>
    </Card>
  );
}
