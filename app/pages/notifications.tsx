import { useSearchParams } from "react-router";
import { LoadState } from "../../components/load-state";
import { MutationForm } from "../../components/items/mutation-form";
import { TablePagination } from "../../components/table-pagination";
import { StatusBadge } from "../../components/ui/badge";
import { Button } from "../../components/ui/button";
import { Card } from "../../components/ui/card";
import { Alert, EmptyState } from "../../components/ui/feedback";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../components/ui/table";
import { MutedText, PageHeading, SectionTitle } from "../../components/ui/typography";
import { useApi } from "../../lib/api";
import type { Page, Row } from "../../lib/contracts";
import { money, text, time } from "../../lib/format";
import { isDemo } from "../../lib/mode";

export default function Notifications() {
  const [params] = useSearchParams();
  const message = params.get("message");
  const page = params.get("page") ?? "1";
  const state = useApi<Page<Row>>(`/api/notifications?${new URLSearchParams({ page })}`);
  if (!state?.data) return <LoadState error={state?.error} />;
  const events = state.data.items;

  return (
    <>
      <PageHeading
        title="Windows notifications"
        description={isDemo
          ? "Sample price alerts. Sending desktop notifications requires the local Windows app."
          : "Automatic local alerts when a newly accepted scraped best price is at or below its target. Each best-price state is alerted at most once."}
      />

      {!isDemo && message && (
        <Alert variant={message === "sent" ? "success" : "error"}>
          {message === "sent"
            ? "Notification submitted to Windows. Visibility depends on Windows notification settings."
            : "Windows notification failed. Check the terminal and that you are signed into the Windows desktop."}
        </Alert>
      )}

      {!isDemo && (
        <Card variant="panel" render={<section />}>
          <SectionTitle>Desktop notification</SectionTitle>
          <MutationForm endpoint="/api/notifications/test">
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
              const currency = text(event.currency) || "SEK";
              return (
                <TableRow key={text(event.id)}>
                  <TableCell>{event.name || "-"}</TableCell>
                  <TableCell>
                    {money(event.unit_price, currency)} / {money(event.target_unit_price, currency)}
                  </TableCell>
                  <TableCell className="whitespace-normal">
                    <StatusBadge tone={event.status === "Sent" ? "success" : event.status === "Failed" ? "error" : "neutral"}>
                      {event.status === "Sent" ? "Notified" : text(event.status)}
                    </StatusBadge>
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
