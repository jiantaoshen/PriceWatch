import { XIcon } from "lucide-react";
import { useSearchParams } from "react-router-dom";
import { LoadState } from "../../components/load-state";
import { TablePagination } from "../../components/table-pagination";
import { Button } from "../../components/ui/button";
import {
  Popover,
  PopoverClose,
  PopoverContent,
  PopoverDescription,
  PopoverHeader,
  PopoverTitle,
  PopoverTrigger,
} from "../../components/ui/popover";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../components/ui/table";
import { money, text, time } from "../../lib/format";
import { useApi } from "../../lib/api";
import type { RunsData } from "../../lib/contracts";
import { cx, ui } from "../../lib/ui";

function statusClass(value: unknown): string {
  if (value === "Success") return ui.tagGood;
  if (value === "Failed") return ui.tagBad;
  return ui.tagWarn;
}

function RunResults({ id, resultsPage }: { id: string; resultsPage: string }) {
  const state = useApi<RunsData>(`/api/runs?${new URLSearchParams({ id, resultsPage })}`);
  if (!state?.data) return <LoadState error={state?.error} />;

  const { results } = state.data;
  if (!results) return <p className={ui.small}>This run is unavailable.</p>;

  return (
    <>
      {results.items.length === 0 ? (
        <p className={ui.small}>No results recorded on this page.</p>
      ) : (
        <ul className="divide-y divide-border">
          {results.items.map((result) => (
            <li key={text(result.id)} className="space-y-1 py-3 first:pt-0 last:pb-0">
              <div className="flex flex-wrap items-start justify-between gap-x-3 gap-y-1">
                <p className="min-w-0 font-medium wrap-anywhere">{result.name}</p>
                <span className={cx(ui.tag, statusClass(result.result_status))}>
                  {result.result_status}
                </span>
              </div>
              <div className="flex flex-wrap items-baseline justify-between gap-x-3 text-muted-foreground">
                <p className="min-w-0 wrap-anywhere">{result.store || "-"}</p>
                <p className="tabular-nums">{money(result.scraped_price)}</p>
              </div>
              {(result.error || result.suspicious_reason) && (
                <p className="text-xs wrap-anywhere text-muted-foreground">
                  {result.error || result.suspicious_reason}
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

export default function Runs() {
  const [params, setParams] = useSearchParams();
  const id = params.get("id");
  const page = params.get("page") ?? "1";
  const resultsPage = params.get("resultsPage") ?? "1";
  const state = useApi<RunsData>(`/api/runs?${new URLSearchParams({ page })}`);

  if (!state?.data) return <LoadState error={state?.error} />;
  const { runs, stats } = state.data;
  const selectedRun = runs.items.find((run) => run.id === id);

  const metrics = [
    { label: "Total runs", value: stats.total },
    { label: "Latest success", value: stats.successful },
    { label: "Latest failures", value: stats.failed },
    { label: "Latest suspicious", value: stats.suspicious },
  ];

  function selectRun(runId?: string) {
    const next = new URLSearchParams(params);
    next.delete("resultsPage");
    if (runId) next.set("id", runId);
    else next.delete("id");
    setParams(next);
  }

  return (
    <>
      <header className="mb-6">
        <h1 className={ui.pageTitle}>Scrape runs</h1>
        <p className={ui.subtitle}>Recent crawler executions and their source-level results from SQLite.</p>
      </header>

      <div className={ui.metricGrid}>
        {metrics.map(({ label, value }) => (
          <div className={ui.metric} key={label}>
            <p className={ui.metricLabel}>{label}</p>
            <p className={ui.metricValue}>{value}</p>
          </div>
        ))}
      </div>

      <section className={ui.panel}>
        <h2 className={ui.sectionTitle}>Recent runs</h2>
        <Popover
          open={Boolean(selectedRun)}
          triggerId={selectedRun ? `run-${selectedRun.id}` : null}
          onOpenChange={(open, details) => selectRun(open ? details.trigger?.getAttribute("data-run-id") ?? undefined : undefined)}
        >
          <Table aria-label="Recent runs">
            <TableHeader>
              <TableRow>
                <TableHead scope="col">Started</TableHead>
                <TableHead scope="col">Status</TableHead>
                <TableHead scope="col">Successful</TableHead>
                <TableHead scope="col">Failed</TableHead>
                <TableHead scope="col">Suspicious</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {runs.items.map((run) => {
                const runId = text(run.id);
                const started = time(run.started_at);

                return (
                  <TableRow key={runId}>
                    <TableCell>
                      <PopoverTrigger
                        id={`run-${runId}`}
                        data-run-id={runId}
                        aria-label={`View run results for ${started}`}
                        className="cursor-pointer rounded-sm font-semibold text-brand underline underline-offset-4 hover:text-brand-dark focus-visible:outline-2 focus-visible:outline-offset-2"
                      >
                        {started}
                      </PopoverTrigger>
                    </TableCell>
                    <TableCell>
                      <span className={cx(ui.tag, statusClass(run.status))}>
                        {run.status}
                      </span>
                    </TableCell>
                    <TableCell>{run.successful}</TableCell>
                    <TableCell>{run.failed}</TableCell>
                    <TableCell>{run.suspicious}</TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
          <PopoverContent
            side="right"
            align="start"
            sideOffset={12}
            className="w-[min(26rem,calc(100vw-2rem))] max-h-[min(32rem,var(--available-height))] gap-3 p-4"
          >
            <div className="flex shrink-0 items-start justify-between gap-3">
              <PopoverHeader>
                <PopoverTitle className="text-base font-semibold">{time(selectedRun?.started_at)}</PopoverTitle>
                <PopoverDescription>Run results</PopoverDescription>
              </PopoverHeader>
              <PopoverClose render={<Button variant="outline" size="icon-sm" />} aria-label="Close run results">
                <XIcon />
              </PopoverClose>
            </div>
            <div className="min-h-0 overflow-y-auto overscroll-contain">
              {selectedRun && <RunResults key={id} id={text(selectedRun.id)} resultsPage={resultsPage} />}
            </div>
          </PopoverContent>
        </Popover>
        {runs.items.length === 0 && (
          <div className={ui.empty}>No scrape runs recorded yet.</div>
        )}
        <TablePagination pagination={runs} label="Scrape runs pagination" />
      </section>
    </>
  );
}
