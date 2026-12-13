import { Link, useSearchParams } from "react-router-dom";
import { LoadState } from "../../components/load-state";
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
  const id = params.get("id") ?? "";
  const state = useApi<RunsData>(`/api/runs?id=${encodeURIComponent(id)}`);
  if (!state?.data) return <LoadState error={state?.error} />;
  const { runs, selectedId, results } = state.data;
  const latest = runs[0];

  const metrics = [
    { label: "Total runs", value: runs.length },
    { label: "Latest success", value: latest?.successful ?? 0 },
    { label: "Latest failures", value: latest?.failed ?? 0 },
    { label: "Latest suspicious", value: latest?.suspicious ?? 0 },
  ];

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
        <div className={ui.tableWrap}>
          <table className={ui.table}>
            <thead>
              <tr>
                <th className={ui.th}>Started</th>
                <th className={ui.th}>Status</th>
                <th className={ui.th}>Successful</th>
                <th className={ui.th}>Failed</th>
                <th className={ui.th}>Suspicious</th>
                <th className={ui.th}>Details</th>
              </tr>
            </thead>
            <tbody>
              {runs.map((run) => (
                <tr key={text(run.id)}>
                  <td className={ui.td}>{time(run.started_at)}</td>
                  <td className={ui.td}>
                    <span className={cx(ui.tag, statusClass(run.status))}>
                      {run.status}
                    </span>
                  </td>
                  <td className={ui.td}>{run.successful}</td>
                  <td className={ui.td}>{run.failed}</td>
                  <td className={ui.td}>{run.suspicious}</td>
                  <td className={ui.td}>
                    <Link
                      to={`/runs?id=${encodeURIComponent(text(run.id))}`}
                      className="font-semibold text-brand hover:underline"
                    >
                      View results →
                    </Link>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        {runs.length === 0 && (
          <div className={ui.empty}>No scrape runs recorded yet.</div>
        )}
      </section>

      {selectedId && (
        <section className={ui.panel}>
          <div className="mb-5 flex flex-wrap items-center justify-between gap-3">
            <h2 className="text-lg font-semibold">Run results</h2>
            <Link className="text-brand hover:underline" to="/runs">
              Close
            </Link>
          </div>
          <div className={ui.tableWrap}>
            <table className={ui.table}>
              <thead>
                <tr>
                  <th className={ui.th}>Item</th>
                  <th className={ui.th}>Store</th>
                  <th className={ui.th}>Status</th>
                  <th className={ui.th}>Price</th>
                  <th className={ui.th}>Reason</th>
                </tr>
              </thead>
              <tbody>
                {results.map((result, index) => (
                  <tr key={index}>
                    <td className={ui.td}>{result.name}</td>
                    <td className={ui.td}>{result.store || "—"}</td>
                    <td className={ui.td}>
                      <span
                        className={cx(ui.tag, statusClass(result.result_status))}
                      >
                        {result.result_status}
                      </span>
                    </td>
                    <td className={ui.td}>{money(result.scraped_price)}</td>
                    <td className={cx(ui.td, "text-muted-foreground")}>
                      {result.error || result.suspicious_reason || "—"}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
      )}
    </>
  );
}
