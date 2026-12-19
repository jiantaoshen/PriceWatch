import { useSearchParams } from "react-router";
import { LoadState } from "../../components/load-state";
import { MutationForm } from "../../components/items/mutation-form";
import { TablePagination } from "../../components/table-pagination";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../components/ui/table";
import { useApi } from "../../lib/api";
import type { Page, Row } from "../../lib/contracts";
import { money, text, time } from "../../lib/format";
import { isDemo } from "../../lib/mode";
import { cx, ui } from "../../lib/ui";

export default function Notifications() {
  const [params] = useSearchParams();
  const message = params.get("message");
  const page = params.get("page") ?? "1";
  const state = useApi<Page<Row>>(`/api/notifications?${new URLSearchParams({ page })}`);
  if (!state?.data) return <LoadState error={state?.error} />;
  const events = state.data.items;

  return (
    <>
      <header className="mb-6">
        <h1 className={ui.pageTitle}>Windows notifications</h1>
        <p className={ui.subtitle}>
          {isDemo
            ? "Sample price alerts. Sending desktop notifications requires the local Windows app."
            : "Automatic local alerts when a newly accepted scraped best price is at or below its target. Each best-price state is alerted at most once."}
        </p>
      </header>

      {!isDemo && message && (
        <div
          className={cx(
            ui.note,
            message === "sent" ? ui.successNote : ui.errorNote,
          )}
        >
          {message === "sent"
            ? "Notification submitted to Windows. Visibility depends on Windows notification settings."
            : "Windows notification failed. Check the terminal and that you are signed into the Windows desktop."}
        </div>
      )}

      {!isDemo && (
        <section className={ui.panel}>
          <h2 className={ui.sectionTitle}>Desktop notification</h2>
          <MutationForm endpoint="/api/notifications/test">
            <button className={ui.secondaryButton} type="submit">
              Send test notification
            </button>
          </MutationForm>
        </section>
      )}

      <section className={ui.panel}>
        <h2 className={ui.sectionTitle}>Recent price alerts</h2>
        <Table aria-label="Recent price alerts">
          <TableHeader>
            <TableRow>
              <TableHead scope="col">Item</TableHead>
              <TableHead scope="col">Price / target</TableHead>
              <TableHead scope="col">Status</TableHead>
              <TableHead scope="col">When</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {events.map((event) => {
              const currency = text(event.currency) || "SEK";
              return (
                <TableRow key={text(event.id)}>
                  <TableCell>{event.name || "-"}</TableCell>
                  <TableCell>
                    {money(event.unit_price, currency)} / {money(event.target_unit_price, currency)}
                  </TableCell>
                  <TableCell className="whitespace-normal">
                    <span
                      className={cx(
                        ui.tag,
                        event.status === "Sent" && ui.tagGood,
                        event.status === "Failed" && ui.tagBad,
                        event.status !== "Sent" &&
                          event.status !== "Failed" &&
                          ui.tagNeutral,
                      )}
                    >
                      {event.status === "Sent" ? "Notified" : text(event.status)}
                    </span>
                    {event.error && <p className={ui.small}>{text(event.error)}</p>}
                  </TableCell>
                  <TableCell>
                    {time(event.sent_at || event.created_at)}
                  </TableCell>
                </TableRow>
              );
            })}
          </TableBody>
        </Table>

        {events.length === 0 && (
          <div className={ui.empty}>No price alerts yet.</div>
        )}
        <TablePagination pagination={state.data} label="Price alerts pagination" />
      </section>
    </>
  );
}
