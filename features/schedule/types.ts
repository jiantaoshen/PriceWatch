export const scheduleWeekdays = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"] as const;

export type ScheduleSettings = {
  at: string;
  frequency: "daily" | "weekly";
  days: string[];
};

export type ScheduleRequest =
  | ({ operation: "save" } & ScheduleSettings)
  | { operation: "run" | "stop" | "enable" | "disable" | "remove" };

export type ScheduleStatus = {
  installed: boolean;
  managed: boolean;
  mismatchReason?: string | null;
  requiresLaunchUpdate?: boolean;
  state?: string;
  nextRun?: string | null;
  lastRun?: string | null;
  lastResult?: number | null;
  frequency?: ScheduleSettings["frequency"] | null;
  at?: string | null;
  days?: string[];
};
