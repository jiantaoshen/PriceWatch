import { SchedulerControl } from "../../components/scheduler-control";
import { ui } from "../../lib/ui";

export default function Schedule() {
  return (
    <>
      <header className="mb-6">
        <h1 className={ui.pageTitle}>Schedule</h1>
        <p className={ui.subtitle}>
          Install and manage Windows Task Scheduler from the website. No manual PowerShell commands required.
        </p>
      </header>

      <SchedulerControl />
    </>
  );
}
