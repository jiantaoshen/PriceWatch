import { isDemo } from "@/lib/mode";
import { scheduleWeekdays } from "./types";
import type { ScheduleController } from "./use-schedule";

export function ScheduleForm({
  schedule, allDays, editSchedule, installed, managed, locked, busy, operate,
}: ScheduleController["form"]) {
  const { at, days } = schedule;
  const scheduleLocked = (installed && !managed) || locked;

  return (
    <section className="mb-5 rounded-xl border bg-white p-5">
      <h2 className="mb-4 text-lg font-semibold text-ink">
        {installed ? "Edit automatic schedule" : "Create automatic schedule"}
      </h2>
      <p className="mb-5 max-w-3xl text-sm/6 text-muted-foreground">
        {isDemo
          ? "These settings show how a weekly schedule is configured."
          : "Runs as your current Windows user while signed in. Save will register or update only this app's task, without a command prompt."}
      </p>

      <form
        className="flex flex-col gap-3"
        onSubmit={(event) => {
          event.preventDefault();
          void operate("save");
        }}
      >
        <div className="grid gap-5 text-sm font-semibold lg:grid-cols-[1fr_auto]">
          <fieldset className="min-w-0" disabled={scheduleLocked}>
            <legend className="mb-2">Days of the week</legend>
            <div className="flex flex-wrap gap-4 rounded-lg border p-3">
              <label className="flex items-center gap-2">
                <input
                  className="size-4 accent-brand"
                  type="checkbox"
                  checked={allDays}
                  onChange={(event) => editSchedule({ days: event.currentTarget.checked ? [...scheduleWeekdays] : [] })}
                />
                All
              </label>
              {scheduleWeekdays.map((name) => (
                <label key={name} className="flex items-center gap-2">
                  <input
                    className="size-4 accent-brand"
                    type="checkbox"
                    checked={days.includes(name)}
                    onChange={(event) => editSchedule({
                      days: event.currentTarget.checked ? [...days, name] : days.filter((day) => day !== name),
                    })}
                  />
                  {name.slice(0, 3)}
                </label>
              ))}
            </div>
          </fieldset>

          <label className="flex flex-col gap-2">
            {isDemo ? "Run at (local time)" : "Run at (Windows local time)"}
            <input
              className="rounded-lg border px-3 py-2.5 focus:outline-2 focus:outline-brand disabled:opacity-60"
              type="time"
              value={at}
              required
              disabled={scheduleLocked}
              onChange={(event) => editSchedule({ at: event.target.value })}
            />
          </label>
        </div>

        <div className="mt-3 flex flex-wrap items-center gap-2.5 text-[13px] font-semibold">
          <button
            type="submit"
            className="rounded-lg bg-brand px-4 py-2.5 text-white enabled:cursor-pointer enabled:hover:bg-brand-dark focus-visible:outline-brand disabled:opacity-50"
            disabled={scheduleLocked || days.length === 0}
          >
            {busy === "save"
              ? "Saving…"
              : installed
                ? "Save schedule"
                : "Install schedule"}
          </button>
          {installed && (
            <button
              type="button"
              className="rounded-lg border border-red-200 bg-white px-4 py-2.5 text-red-700 enabled:cursor-pointer enabled:hover:bg-red-50 focus-visible:outline-brand disabled:opacity-50"
              disabled={!managed || locked}
              onClick={() => void operate("remove")}
            >
              Delete scheduled task
            </button>
          )}
        </div>
      </form>

      <p className="mt-5 text-xs/5 text-muted-foreground">
        {isDemo
          ? "Open the local Windows app to edit a schedule."
          : "Requires Windows, the .NET Playwright worker with Firefox, and an existing SQLite database. If permissions block registration, launch the website under the Windows account that should own the task."}
      </p>
    </section>
  );
}
