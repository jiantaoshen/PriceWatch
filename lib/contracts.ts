export type Row = Record<string, string | number | null>;

export type PageInfo = { page: number; hasNext: boolean };
export type Page<T> = PageInfo & { items: T[] };

export type ProductListData = Page<{ item: Row; belowTarget: boolean; changePercent: string | null }> & {
  counts: Record<"active" | "archived" | "below" | "drops" | "increases", number>;
};

export type ItemDetails = {
  item: Row;
  sources: Row[];
  archivedSources: Row[];
  bestHistory: Row[];
};

export type RunsData = {
  runs: Page<Row>;
  selectedId?: string;
  results?: Page<Row>;
  stats: { total: number; successful: number; failed: number; suspicious: number };
};
export type Capabilities = { scheduler: boolean };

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
