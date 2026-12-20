import { ScheduleForm } from "./schedule-form";
import { ScheduleStatus } from "./schedule-status";
import { useSchedule } from "./use-schedule";

export function ScheduleControl() {
  const { status, form } = useSchedule();

  return (
    <>
      <ScheduleStatus {...status} />
      <ScheduleForm {...form} />
    </>
  );
}
