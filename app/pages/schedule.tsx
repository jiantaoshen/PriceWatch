import { SchedulerControl } from "../../components/scheduler-control";
import { PageHeading } from "../../components/ui/typography";
import { isDemo } from "../../lib/mode";

export default function Schedule() {
  return (
    <>
      <PageHeading
        title="Schedule"
        description={isDemo
          ? "Preview the task status and settings for a sample schedule."
          : "Install and manage Windows Task Scheduler from the website. No manual PowerShell commands required."}
      />

      <SchedulerControl />
    </>
  );
}
