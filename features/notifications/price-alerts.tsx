import { useState } from "react";
import { useSearchParams } from "react-router";
import { LoadState } from "@/components/load-state";
import { MutationForm } from "@/components/mutation-form";
import { TablePagination } from "@/components/table-pagination";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Alert, EmptyState } from "@/components/ui/feedback";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { MutedText, SectionTitle } from "@/components/ui/typography";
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
        <Alert variant="success">
          Notification submitted to Windows. Visibility depends on Windows notification settings.
        </Alert>
      )}

      {!isDemo && (
        <Card variant="panel" render={<section />}>
          <SectionTitle>Desktop notification</SectionTitle>
          <MutationForm endpoint="/api/notifications/test" onSubmitCapture={() => setSubmitted(true)}>
            <Button type="submit" variant="secondary-outline" size="compact">
              Send test notification
            </Button>
          </MutationForm>
        </Card>
      )}

      <Card variant="panel" render={<section />}>
        <SectionTitle>Recent price alerts</SectionTitle>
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
              const { currency } = event;
              return (
                <TableRow key={text(event.id)}>
                  <TableCell>{event.name}</TableCell>
                  <TableCell>
                    {money(event.price, currency)} / {money(event.target_price, currency)}
                  </TableCell>
                  <TableCell className="whitespace-normal">
                    <span className={`inline-block rounded-md px-2 py-1 text-xs font-medium ${
                      event.status === "Sent" ? "bg-green-50 text-green-800"
                        : event.status === "Failed" ? "bg-red-50 text-red-800" : "bg-slate-100 text-muted-foreground"
                    }`}>
                      {event.status === "Sent" ? "Notified" : text(event.status)}
                    </span>
                    {event.error && <MutedText size="xs">{text(event.error)}</MutedText>}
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
          <EmptyState>No price alerts yet.</EmptyState>
        )}
        <TablePagination pagination={state.data} label="Price alerts pagination" />
      </Card>
    </>
  );
}
