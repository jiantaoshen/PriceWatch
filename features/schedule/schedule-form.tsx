import { isDemo } from "@/lib/mode";
import { Button, ButtonRow } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { MutedText, SectionTitle } from "@/components/ui/typography";
import { scheduleWeekdays } from "./types";
import type { ScheduleController } from "./use-schedule";

export function ScheduleForm({
  schedule, allDays, editSchedule, installed, managed, locked, busy, operate,
}: ScheduleController["form"]) {
  const { at, days } = schedule;
  const scheduleLocked = (installed && !managed) || locked;

  return (
    <Card variant="panel" render={<section />}>
      <SectionTitle>
        {installed ? "Edit automatic schedule" : "Create automatic schedule"}
      </SectionTitle>
      <MutedText className="mb-5 max-w-3xl leading-6">
        {isDemo
          ? "These settings show how a weekly schedule is configured."
          : "Runs as your current Windows user while signed in. Save will register or update only this app's task, without a command prompt."}
      </MutedText>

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

        <ButtonRow className="mt-3">
          <Button
            type="submit"
            variant="brand"
            size="compact"
            disabled={scheduleLocked || days.length === 0}
          >
            {busy === "save"
              ? "Saving…"
              : installed
                ? "Save schedule"
                : "Install schedule"}
          </Button>
          {installed && (
            <Button
              type="button"
              variant="destructive-outline"
              size="compact"
              disabled={!managed || locked}
              onClick={() => void operate("remove")}
            >
              Delete scheduled task
            </Button>
          )}
        </ButtonRow>
      </form>

      <MutedText size="xs" className="mt-5">
        {isDemo
          ? "Open the local Windows app to edit a schedule."
          : "Requires Windows, the .NET Playwright worker with Firefox, and an existing SQLite database. If permissions block registration, launch the website under the Windows account that should own the task."}
      </MutedText>
    </Card>
  );
}
