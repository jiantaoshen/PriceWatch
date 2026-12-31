import { XIcon } from "lucide-react";
import { useLayoutEffect, useRef } from "react";
import { useSearchParams } from "react-router";
import { LoadState } from "@/components/load-state";
import { TablePagination } from "@/components/table-pagination";
import { money, text, time } from "@/lib/format";
import { useApi } from "@/lib/api";
import type { RunsData } from "./types";

function RunResults({ id, resultsPage }: { id: string; resultsPage: string }) {
  const state = useApi<RunsData>(`/api/runs?${new URLSearchParams({ id, resultsPage })}`);
  if (!state?.data) return <LoadState error={state?.error} />;

  const { results } = state.data;
  if (!results) return <p className="text-xs/5 text-muted-foreground">This run is unavailable.</p>;

  return (
    <>
      {results.items.length === 0 ? (
        <p className="text-xs/5 text-muted-foreground">No results recorded on this page.</p>
      ) : (
        <ul className="divide-y divide-border">
          {results.items.map((result) => (
            <li key={text(result.id)} className="space-y-1 py-3 first:pt-0 last:pb-0">
              <div className="flex flex-wrap items-start justify-between gap-x-3 gap-y-1">
                <p className="min-w-0 font-medium wrap-anywhere">{result.name}</p>
                <span className={`rounded-md px-2 py-1 text-xs font-medium ${
                  result.result_status === "Success" ? "bg-green-50 text-green-800"
                    : result.result_status === "Failed" ? "bg-red-50 text-red-800" : "bg-amber-50 text-amber-800"
                }`}>
                  {result.result_status}
                </span>
              </div>
              <div className="flex flex-wrap items-baseline justify-between gap-x-3 text-muted-foreground">
                <p className="min-w-0 wrap-anywhere">{result.store}</p>
                <p className="tabular-nums">{money(result.scraped_price)}</p>
              </div>
              {result.error && (
                <p className="text-xs wrap-anywhere text-muted-foreground">
                  {result.error}
                </p>
              )}
            </li>
          ))}
        </ul>
      )}
      <TablePagination pagination={results} label="Run results pagination" param="resultsPage" />
    </>
  );
}

export function ScrapeRuns() {
  const [params, setParams] = useSearchParams();
  const id = params.get("id");
  const page = params.get("page") ?? "1";
  const resultsPage = params.get("resultsPage") ?? "1";
  const state = useApi<RunsData>(`/api/runs?${new URLSearchParams({ page })}`);

  const selectedRun = state?.data?.runs.items.find((run) => run.id === id);
  const trigger = useRef<HTMLButtonElement>(null);
  const panel = useRef<HTMLDialogElement>(null);

  useLayoutEffect(() => {
    const dialog = panel.current;
    if (!dialog || !trigger.current) return;
    if (!dialog.matches(":popover-open")) dialog.showPopover({ source: trigger.current });
    dialog.querySelector("button")?.focus({ preventScroll: true });
  }, [selectedRun, resultsPage]);

  if (!state?.data) return <LoadState error={state?.error} />;
  const { runs } = state.data;

  function selectRun(runId?: string) {
    const next = new URLSearchParams(params);
    next.delete("resultsPage");
    if (runId) next.set("id", runId);
    else next.delete("id");
    setParams(next);
  }

  return (
    <section className="mb-5 rounded-xl border bg-white p-5">
      <h2 className="mb-4 text-lg font-semibold text-ink">Recent runs</h2>
      <div className="overflow-x-auto">
        <table aria-label="Recent runs" className="w-full text-sm whitespace-nowrap">
          <thead>
            <tr className="h-10 border-b hover:bg-muted/50 *:px-2 *:text-left *:font-medium">
              <th scope="col">Started</th>
              <th scope="col">Status</th>
              <th scope="col">Successful</th>
              <th scope="col">Failed</th>
            </tr>
          </thead>
          <tbody className="divide-y">
            {runs.items.map((run) => {
              const selected = run.id === id;
              const started = time(run.started_at);

              return (
                <tr key={run.id} className="hover:bg-muted/50 has-aria-expanded:bg-muted/50 *:p-2">
                  <td>
                    <button
                      ref={selected ? trigger : null}
                      type="button"
                      popoverTarget={selected ? "run-results" : undefined}
                      aria-haspopup="dialog"
                      aria-expanded={selected}
                      aria-label={`View run results for ${started}`}
                      className="cursor-pointer font-semibold text-brand underline underline-offset-4 hover:text-brand-dark"
                      onClick={(event) => {
                        if (selected) return;
                        event.preventDefault();
                        selectRun(run.id);
                      }}
                    >
                      {started}
                    </button>
                  </td>
                  <td>
                    <span className={`inline-block rounded-md px-2 py-1 text-xs font-medium ${
                      run.status === "Success" ? "bg-green-50 text-green-800"
                        : run.status === "Failed" ? "bg-red-50 text-red-800" : "bg-amber-50 text-amber-800"
                    }`}>
                      {run.status}
                    </span>
                  </td>
                  <td>{run.successful}</td>
                  <td>{run.failed}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      {selectedRun && (
        <dialog
          key={selectedRun.id}
          ref={panel}
          id="run-results"
          popover="auto"
          aria-labelledby="run-title"
          aria-describedby="run-description"
          onBlur={(event) => {
            const next = event.relatedTarget;
            if (next && !event.currentTarget.contains(next) && !next.closest('[aria-haspopup="dialog"]')) {
              event.currentTarget.hidePopover();
            }
          }}
          onToggle={(event) => {
            if (event.newState !== "closed") return;
            // Light dismissal can arrive after a click has navigated to a different run.
            if (new URLSearchParams(window.location.search).get("id") !== selectedRun.id) return;
            if (document.activeElement === document.body) trigger.current?.focus({ preventScroll: true });
            selectRun();
          }}
        >
          <div className="flex items-start justify-between">
            <div>
              <h3 id="run-title" className="text-base font-semibold">{time(selectedRun.started_at)}</h3>
              <p id="run-description" className="text-muted-foreground">Run results</p>
            </div>
            <button
              type="button"
              popoverTarget="run-results"
              popoverTargetAction="hide"
              aria-label="Close run results"
              className="cursor-pointer rounded-lg border p-2 hover:bg-soft"
            >
              <XIcon className="size-4" />
            </button>
          </div>
          <div className="overflow-y-auto overscroll-contain">
            <RunResults id={selectedRun.id} resultsPage={resultsPage} />
          </div>
        </dialog>
      )}
      {runs.items.length === 0 && (
        <p className="rounded-xl border border-dashed border-line px-6 py-10 text-center text-sm text-muted-foreground">
          No scrape runs recorded yet.
        </p>
      )}
      <TablePagination pagination={runs} label="Scrape runs pagination" resetParams={["id", "resultsPage"]} />
    </section>
  );
}
