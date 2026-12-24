import { ScheduleControl } from "@/features/schedule/schedule-control";
import { PageHeading } from "@/components/ui/typography";
import { isDemo } from "@/lib/mode";

export default function Schedule() {
  return (
    <>
      <PageHeading
        title="Schedule"
        description={isDemo
          ? "Preview the task status and settings for a sample schedule."
          : "Choose when Windows checks your tracked prices automatically."}
      />

      <ScheduleControl />
    </>
  );
}
