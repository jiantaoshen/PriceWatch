import { scheduleWeekdays } from "@/features/schedule/types";
import type { ScheduleSettings, ScheduleStatus } from "@/features/schedule/types";

const sampleSchedule: ScheduleSettings = {
  at: "09:00",
  frequency: "weekly",
  days: ["Monday", "Wednesday", "Friday"],
};

function nextRun({ at, frequency, days }: ScheduleSettings, now: Date): string {
  const [hours, minutes] = at.split(":").map(Number);
  const next = new Date(now);
  next.setHours(hours, minutes, 0, 0);
  if (next <= now) next.setDate(next.getDate() + 1);

  while (frequency === "weekly" && !days.includes(scheduleWeekdays[(next.getDay() + 6) % 7])) {
    next.setDate(next.getDate() + 1);
    next.setHours(hours, minutes, 0, 0);
  }
  return next.toISOString();
}

export function getDemoSchedule(): ScheduleStatus {
  const now = new Date();
  return {
    ...sampleSchedule,
    installed: true,
    managed: true,
    state: "Ready",
    nextRun: nextRun(sampleSchedule, now),
    lastRun: new Date(now.getTime() - 86_400_000).toISOString(),
    lastResult: 0,
  };
}
