import { useEffect, useRef } from "react";
import { Link, useLocation, useSearchParams } from "react-router-dom";
import { LoadState } from "../../components/load-state";
import { TablePagination } from "../../components/table-pagination";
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

export default function Runs() {
  const [params] = useSearchParams();
  const { hash, key } = useLocation();
  const id = params.get("id") ?? "";
  const page = params.get("page") ?? "1";
  const resultsPage = params.get("resultsPage") ?? "1";
  const state = useApi<RunsData>(`/api/runs?${new URLSearchParams({ id, page, resultsPage })}`);
  const resultsHeading = useRef<HTMLHeadingElement>(null);
  const lastShown = useRef<{ id: string; page: number } | null>(null);
  const selectedId = state?.data?.selectedId;
  const results = state?.data?.results;

  useEffect(() => {
    if (!id) lastShown.current = null;
    if (!selectedId || !results || !resultsHeading.current) return;
    const previous = lastShown.current;
    if (hash !== "#run-results" && previous?.id === selectedId && previous.page === results.page) return;

    resultsHeading.current.focus({ preventScroll: true });
    resultsHeading.current.scrollIntoView({ block: "start" });
    lastShown.current = { id: selectedId, page: results.page };
  }, [hash, id, key, results, selectedId]);

  if (!state?.data) return <LoadState error={state?.error} />;
  const { runs, stats } = state.data;

  const metrics = [
    { label: "Total runs", value: stats.total },
    { label: "Latest success", value: stats.successful },
    { label: "Latest failures", value: stats.failed },
    { label: "Latest suspicious", value: stats.suspicious },
  ];

  function runLink(runId?: string) {
    const next = new URLSearchParams(params);
    next.delete("resultsPage");
    if (runId) next.set("id", runId);
    else next.delete("id");
    return { search: next.toString(), hash: runId ? "#run-results" : "" };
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
        <Table aria-label="Recent runs">
          <TableHeader>
            <TableRow>
              <TableHead scope="col">Started</TableHead>
              <TableHead scope="col">Status</TableHead>
              <TableHead scope="col">Successful</TableHead>
              <TableHead scope="col">Failed</TableHead>
              <TableHead scope="col">Suspicious</TableHead>
              <TableHead scope="col">Details</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {runs.items.map((run) => (
              <TableRow key={text(run.id)}>
                <TableCell>{time(run.started_at)}</TableCell>
                <TableCell>
                  <span className={cx(ui.tag, statusClass(run.status))}>
                    {run.status}
                  </span>
                </TableCell>
                <TableCell>{run.successful}</TableCell>
                <TableCell>{run.failed}</TableCell>
                <TableCell>{run.suspicious}</TableCell>
                <TableCell>
                  <Link to={runLink(text(run.id))} className="font-semibold text-brand hover:underline">
                    View results →
                  </Link>
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
        {runs.items.length === 0 && (
          <div className={ui.empty}>No scrape runs recorded yet.</div>
        )}
        <TablePagination pagination={runs} label="Scrape runs pagination" />
      </section>

      {selectedId && results && (
        <section className={ui.panel} aria-labelledby="run-results">
          <div className="mb-5 flex flex-wrap items-center justify-between gap-3">
            <h2 ref={resultsHeading} id="run-results" tabIndex={-1} className="scroll-mt-32 text-lg font-semibold md:scroll-mt-20">
              Run results
            </h2>
            <Link className="text-brand hover:underline" to={runLink()}>
              Close
            </Link>
          </div>
          <Table aria-label="Run results">
            <TableHeader>
              <TableRow>
                <TableHead scope="col">Item</TableHead>
                <TableHead scope="col">Store</TableHead>
                <TableHead scope="col">Status</TableHead>
                <TableHead scope="col">Price</TableHead>
                <TableHead scope="col">Reason</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {results.items.map((result) => (
                <TableRow key={text(result.id)}>
                  <TableCell>{result.name}</TableCell>
                  <TableCell>{result.store || "-"}</TableCell>
                  <TableCell>
                    <span className={cx(ui.tag, statusClass(result.result_status))}>
                      {result.result_status}
                    </span>
                  </TableCell>
                  <TableCell>{money(result.scraped_price)}</TableCell>
                  <TableCell className="whitespace-normal text-muted-foreground">
                    {result.error || result.suspicious_reason || "-"}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
          {results.items.length === 0 && (
            <p className={ui.empty}>No results recorded for this run.</p>
          )}
          <TablePagination pagination={results} label="Run results pagination" param="resultsPage" />
        </section>
      )}
    </>
  );
}
