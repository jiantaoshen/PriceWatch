import { ScheduleControl } from "@/features/schedule/schedule-control";
import { isDemo } from "@/lib/mode";

export function Schedule() {
  return (
    <>
      <header className="mb-6">
        <h1 className="mb-2 text-3xl font-semibold tracking-tight text-ink">Schedule</h1>
        <p className="max-w-3xl text-sm/6 text-muted-foreground">
          {isDemo
            ? "Preview the task status and settings for a sample schedule."
            : "Choose when Windows checks your tracked prices automatically."}
        </p>
      </header>
      <ScheduleControl />
    </>
  );
}
