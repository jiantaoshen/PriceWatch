import { XIcon } from "lucide-react";
import { useSearchParams } from "react-router";
import { LoadState } from "@/components/load-state";
import { TablePagination } from "@/components/table-pagination";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/feedback";
import {
  Popover,
  PopoverClose,
  PopoverContent,
  PopoverDescription,
  PopoverHeader,
  PopoverTitle,
  PopoverTrigger,
} from "@/components/ui/popover";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { MutedText, SectionTitle } from "@/components/ui/typography";
import { money, text, time } from "@/lib/format";
import { useApi } from "@/lib/api";
import type { RunsData } from "./types";

function RunResults({ id, resultsPage }: { id: string; resultsPage: string }) {
  const state = useApi<RunsData>(`/api/runs?${new URLSearchParams({ id, resultsPage })}`);
  if (!state?.data) return <LoadState error={state?.error} />;

  const { results } = state.data;
  if (!results) return <MutedText size="xs">This run is unavailable.</MutedText>;

  return (
    <>
      {results.items.length === 0 ? (
        <MutedText size="xs">No results recorded on this page.</MutedText>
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

  if (!state?.data) return <LoadState error={state?.error} />;
  const { runs } = state.data;
  const selectedRun = runs.items.find((run) => run.id === id);

  function selectRun(runId?: string) {
    const next = new URLSearchParams(params);
    next.delete("resultsPage");
    if (runId) next.set("id", runId);
    else next.delete("id");
    setParams(next);
  }

  return (
    <>
      <Card variant="panel" render={<section />}>
        <SectionTitle>Recent runs</SectionTitle>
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
                      <span className={`inline-block rounded-md px-2 py-1 text-xs font-medium ${
                        run.status === "Success" ? "bg-green-50 text-green-800"
                          : run.status === "Failed" ? "bg-red-50 text-red-800" : "bg-amber-50 text-amber-800"
                      }`}>
                        {run.status}
                      </span>
                    </TableCell>
                    <TableCell>{run.successful}</TableCell>
                    <TableCell>{run.failed}</TableCell>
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
          <EmptyState>No scrape runs recorded yet.</EmptyState>
        )}
        <TablePagination pagination={runs} label="Scrape runs pagination" />
      </Card>
    </>
  );
}
