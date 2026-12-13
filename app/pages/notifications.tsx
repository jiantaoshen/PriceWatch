import { useSearchParams } from "react-router-dom";
import { LoadState } from "../../components/load-state";
import { MutationForm } from "../../components/items/mutation-form";
import { useApi } from "../../lib/api";
import type { Row } from "../../lib/contracts";
import { money, text, time } from "../../lib/format";
import { cx, ui } from "../../lib/ui";
export default function Notifications() {
  const [params] = useSearchParams();
  const message = params.get("message");
  const state = useApi<Row[]>("/api/notifications");
  if (!state?.data) return <LoadState error={state?.error} />;
  const events = state.data;

  return (
    <>
      <header className="mb-6">
        <h1 className={ui.pageTitle}>Windows notifications</h1>
        <p className={ui.subtitle}>
          Automatic local alerts when a newly accepted scraped best price is at or below its target. Each best-price state is alerted at most once.
        </p>
      </header>

      {message && (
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

      <section className={ui.panel}>
        <h2 className={ui.sectionTitle}>Desktop notification</h2>
        <MutationForm endpoint="/api/notifications/test">
          <button className={ui.secondaryButton} type="submit">
            Send test notification
          </button>
        </MutationForm>
      </section>

      <section className={ui.panel}>
        <h2 className={ui.sectionTitle}>Recent price alerts</h2>
        <div className={ui.tableWrap}>
          <table className={ui.table}>
            <thead>
              <tr>
                <th className={ui.th}>Item</th>
                <th className={ui.th}>Price / target</th>
                <th className={ui.th}>Status</th>
                <th className={ui.th}>When</th>
              </tr>
            </thead>
            <tbody>
              {events.map((event) => (
                <tr key={text(event.id)}>
                  <td className={ui.td}>{event.name || "—"}</td>
                  <td className={ui.td}>
                    {money(event.unit_price)} / {money(event.target_unit_price)}{" "}
                    {text(event.currency)}
                  </td>
                  <td className={ui.td}>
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
                  </td>
                  <td className={ui.td}>
                    {time(event.sent_at || event.created_at)}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>

        {events.length === 0 && (
          <div className={ui.empty}>No price alerts yet.</div>
        )}
      </section>
    </>
  );
}
