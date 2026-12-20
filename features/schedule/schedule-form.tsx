import { isDemo } from "@/lib/mode";
import { Button, ButtonRow } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Input, Select } from "@/components/ui/input";
import { MutedText, SectionTitle } from "@/components/ui/typography";
import { scheduleWeekdays } from "./types";
import type { ScheduleSettings } from "./types";
import type { ScheduleController } from "./use-schedule";

export function ScheduleForm({
  schedule, editSchedule, installed, managed, locked, busy, operate,
}: ScheduleController["form"]) {
  const { at, frequency, days: selectedDays } = schedule;
  const scheduleLocked = (installed && !managed) || locked;
  const chosenDays = new Set(selectedDays);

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
        <div className="grid grid-cols-1 gap-5 md:grid-cols-2">
          <label className="flex flex-col gap-2 text-[13px] font-semibold text-ink">
            Repeat
            <Select
              value={frequency}
              disabled={scheduleLocked}
              onChange={(event) =>
                editSchedule({ frequency: event.target.value as ScheduleSettings["frequency"] })
              }
            >
              <option value="daily">Every day</option>
              <option value="weekly">Selected weekdays</option>
            </Select>
          </label>

          <label className="flex flex-col gap-2 text-[13px] font-semibold text-ink">
            {isDemo ? "Run at (local time)" : "Run at (Windows local time)"}
            <Input
              type="time"
              value={at}
              required
              disabled={scheduleLocked}
              onChange={(event) => editSchedule({ at: event.target.value })}
            />
          </label>
        </div>

        {frequency === "weekly" && (
          <fieldset
            className="rounded-lg border border-line p-3.5"
            disabled={scheduleLocked}
          >
            <legend className="px-2 text-[13px] font-semibold">
              Days of the week
            </legend>
            <div className="flex flex-wrap gap-x-5 gap-y-3">
              {scheduleWeekdays.map((name) => (
                <label className="inline-flex items-center gap-2 text-[13px] font-semibold" key={name}>
                  <Input
                    type="checkbox"
                    checked={chosenDays.has(name)}
                    onChange={(event) => {
                      const checked = event.currentTarget.checked;
                      const days = checked
                        ? [...selectedDays, name]
                        : selectedDays.filter((value) => value !== name);
                      editSchedule({ days });
                    }}
                  />
                  {name.slice(0, 3)}
                </label>
              ))}
            </div>
          </fieldset>
        )}

        <ButtonRow className="mt-3">
          <Button
            type="submit"
            variant="brand"
            size="compact"
            disabled={
              scheduleLocked ||
              (frequency === "weekly" && selectedDays.length === 0)
            }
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
