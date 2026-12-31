import { useCallback, useEffect, useRef, useState } from "react";
import { getSchedule, updateSchedule } from "./api";
import { scheduleWeekdays } from "./types";
import type { ScheduleRequest, ScheduleSettings, ScheduleStatus } from "./types";
import { isDemo } from "@/lib/mode";

type Operation = ScheduleRequest["operation"];
type ScheduleDraft = Pick<ScheduleSettings, "at" | "days">;

const successMessages: Record<Operation, string> = {
  save: "Schedule saved in Windows Task Scheduler.",
  run: "Run requested. Check Scrape runs for the actual result.",
  stop: "Stop requested.",
  enable: "Automatic runs enabled.",
  disable: "Automatic runs disabled.",
  remove: "Scheduled task deleted. Your data was not deleted.",
};

export function useSchedule() {
  const [task, setTask] = useState<ScheduleStatus | null>(null);
  const [loading, setLoading] = useState(true);
  const [refreshing, setRefreshing] = useState(false);
  const [busy, setBusy] = useState<Operation | null>(null);
  const [error, setError] = useState("");
  const [statusError, setStatusError] = useState("");
  const [message, setMessage] = useState("");
  const [draft, setDraft] = useState<ScheduleDraft | null>(null);
  const schedule = draft ?? {
    at: task?.at || "09:00",
    days: task?.frequency === "weekly" ? task.days ?? [] : [...scheduleWeekdays],
  };
  const { at, days } = schedule;
  const allDays = days.length === scheduleWeekdays.length;
  const running = task?.state === "Running";

  // A GET started before a mutation must never overwrite that mutation's result.
  const operationRevision = useRef(0);

  const refresh = useCallback(async (signal?: AbortSignal) => {
    const revision = operationRevision.current;
    setRefreshing(true);

    try {
      const result = await getSchedule(signal);

      if (signal?.aborted || revision !== operationRevision.current) return;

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

  function editSchedule(changes: Partial<ScheduleDraft>) {
    setDraft({ ...schedule, ...changes });
  }

  async function operate(operation: Operation) {
    if (isDemo || busy) return;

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

    if (operation === "save" && days.length === 0) {
      setError("Please select at least one day.");
      return;
    }

    operationRevision.current += 1;
    setBusy(operation);
    setMessage("");
    setError("");

    try {
      const body: ScheduleRequest =
        operation === "save"
          ? {
              operation,
              at,
              frequency: allDays ? "daily" : "weekly",
              days: allDays ? [] : days,
            }
          : { operation };

      const result = await updateSchedule(body);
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
  const managed = installed && !!task?.managed;
  const disabled = task?.state === "Disabled";
  const locked = isDemo || Boolean(busy) || loading;

  return {
    status: {
      task, installed, managed, running, disabled, locked, busy, loading,
      refreshing, refresh, operate, message, error: error || statusError,
    },
    form: {
      schedule, allDays, editSchedule, installed, managed, locked, busy, operate,
    },
  };
}

export type ScheduleController = ReturnType<typeof useSchedule>;
