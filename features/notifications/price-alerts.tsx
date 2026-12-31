import { useState } from "react";
import { useSearchParams } from "react-router";
import { LoadState } from "@/components/load-state";
import { MutationForm } from "@/components/mutation-form";
import { TablePagination } from "@/components/table-pagination";
import { useApi } from "@/lib/api";
import type { PriceAlert } from "./types";
import type { Page } from "@/lib/contracts";
import { money, text, time } from "@/lib/format";
import { isDemo } from "@/lib/mode";

export function PriceAlerts() {
  const [params] = useSearchParams();
  const [submitted, setSubmitted] = useState(false);
  const page = params.get("page") ?? "1";
  const state = useApi<Page<PriceAlert>>(`/api/notifications?${new URLSearchParams({ page })}`);
  if (!state?.data) return <LoadState error={state?.error} />;
  const events = state.data.items;

  return (
    <>
      {!isDemo && !submitted && params.get("message") === "sent" && (
        <p className="mb-5 rounded-lg border border-green-200 bg-green-50 p-4 text-[13px]/6 text-green-800">
          Notification submitted to Windows. Visibility depends on Windows notification settings.
        </p>
      )}

      {!isDemo && (
        <section className="mb-5 rounded-xl border bg-white p-5">
          <h2 className="mb-4 text-lg font-semibold text-ink">Desktop notification</h2>
          <MutationForm endpoint="/api/notifications/test" onSubmitCapture={() => setSubmitted(true)}>
            <button type="submit" className="cursor-pointer rounded-lg border border-line bg-white px-4 py-2.5 text-[13px] font-semibold text-ink hover:bg-soft focus-visible:outline-brand">
              Send test notification
            </button>
          </MutationForm>
        </section>
      )}

      <section className="mb-5 rounded-xl border bg-white p-5">
        <h2 className="mb-4 text-lg font-semibold text-ink">Recent price alerts</h2>
        <div className="overflow-x-auto">
          <table aria-label="Recent price alerts" className="w-full text-sm whitespace-nowrap">
            <thead>
              <tr className="h-10 border-b hover:bg-muted/50 *:px-2 *:text-left *:font-medium">
                <th scope="col">Item</th>
                <th scope="col">Price / target</th>
                <th scope="col">Status</th>
                <th scope="col">When</th>
              </tr>
            </thead>
            <tbody className="divide-y">
              {events.map((event) => {
                const { currency } = event;
                return (
                  <tr key={text(event.id)} className="hover:bg-muted/50 *:p-2">
                    <td>{event.name}</td>
                    <td>
                      {money(event.price, currency)} / {money(event.target_price, currency)}
                    </td>
                    <td className="whitespace-normal">
                      <span className={`inline-block rounded-md px-2 py-1 text-xs font-medium ${
                        event.status === "Sent" ? "bg-green-50 text-green-800"
                          : event.status === "Failed" ? "bg-red-50 text-red-800" : "bg-slate-100 text-muted-foreground"
                      }`}>
                        {event.status === "Sent" ? "Notified" : text(event.status)}
                      </span>
                      {event.error && <p className="text-xs/5 text-muted-foreground">{text(event.error)}</p>}
                    </td>
                    <td>{time(event.sent_at || event.created_at)}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>

        {events.length === 0 && (
          <p className="rounded-xl border border-dashed border-line px-6 py-10 text-center text-sm text-muted-foreground">
            No price alerts yet.
          </p>
        )}
        <TablePagination pagination={state.data} label="Price alerts pagination" />
      </section>
    </>
  );
}
