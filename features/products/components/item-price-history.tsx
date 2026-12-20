import { useSearchParams } from "react-router";
import { TablePagination } from "@/components/table-pagination";
import { StatusBadge } from "@/components/ui/badge";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { MutedText, SectionTitle } from "@/components/ui/typography";
import { isDemo } from "@/lib/mode";
import { usePriceHistory } from "@/features/products/api";
import { LoadState } from "@/components/load-state";
import { Card } from "@/components/ui/card";
import { money, text, time } from "@/lib/format";

export function ItemPriceHistory({ id, currency }: { id: string; currency: string }) {
  const [params] = useSearchParams();
  const page = params.get("page") ?? "1";
  const state = usePriceHistory(id, page);
  const history = state?.data;

  return (
    <Card variant="panel" render={<section />}>
      <SectionTitle>Recent Price History</SectionTitle>
      <MutedText size="xs" className="mb-3">
        {isDemo
          ? "Sample price history includes normal and suspicious prices."
          : "Suspicious prices are recorded automatically and can trigger a target-price notification."}
      </MutedText>
      {history ? (
        <>
          <Table aria-label="Recent price history">
            <TableHeader>
              <TableRow>
                <TableHead scope="col">Time</TableHead>
                <TableHead scope="col">Store</TableHead>
                <TableHead scope="col">Price</TableHead>
                <TableHead scope="col">Quantity</TableHead>
                <TableHead scope="col">Unit Price</TableHead>
                <TableHead scope="col">Method</TableHead>
                <TableHead scope="col">Status</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {history.items.map((price) => {
                const excluded = Boolean(price.excluded);
                const suspicious = price.result_status === "Suspicious";

                return (
                  <TableRow key={text(price.id)} className={excluded ? "bg-slate-50 text-muted-foreground" : undefined}>
                    <TableCell>{time(price.recorded_at)}</TableCell>
                    <TableCell>{price.store}</TableCell>
                    <TableCell className={excluded ? "line-through" : undefined}>{money(price.price, currency)}</TableCell>
                    <TableCell>{price.quantity}</TableCell>
                    <TableCell className={excluded ? "line-through" : undefined}>{money(price.unit_price, currency)}</TableCell>
                    <TableCell>{price.origin}</TableCell>
                    <TableCell>
                      {excluded ? (
                        <StatusBadge title={`Excluded at ${time(price.excluded_at)}`}>
                          Excluded
                        </StatusBadge>
                      ) : suspicious ? (
                        <StatusBadge tone="warning" title={text(price.suspicious_reason)}>
                          Suspicious
                        </StatusBadge>
                      ) : (
                        <StatusBadge tone="success">Normal</StatusBadge>
                      )}
                    </TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
          {history.items.length === 0 && <MutedText className="mt-3">No price history yet.</MutedText>}
          <TablePagination pagination={history} label="Price history pagination" />
        </>
      ) : (
        <LoadState error={state?.error} />
      )}
    </Card>
  );
}
