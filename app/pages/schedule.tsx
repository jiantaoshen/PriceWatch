import { SchedulerControl } from "../../components/scheduler-control";
import { isDemo } from "../../lib/mode";
import { cx, ui } from "../../lib/ui";

export default function Schedule() {
  return (
    <>
      <header className="mb-6">
        <h1 className={ui.pageTitle}>Schedule</h1>
        {!isDemo && (
          <p className={ui.subtitle}>
            Install and manage Windows Task Scheduler from the website. No manual PowerShell commands required.
          </p>
        )}
      </header>

      {isDemo ? (
        <section className={ui.panel}>
          <h2 className={ui.sectionTitle}>Windows Task Scheduler</h2>
          <p className={cx(ui.muted, "leading-6")}>
            The local Windows app can run daily or weekly price checks. Scraping and scheduling are local features.
          </p>
        </section>
      ) : <SchedulerControl />}
    </>
  );
}
