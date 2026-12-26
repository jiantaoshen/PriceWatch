import { useSearchParams } from "react-router";
import { TablePagination } from "@/components/table-pagination";
import { StatusBadge } from "@/components/ui/badge";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { MutedText, SectionTitle } from "@/components/ui/typography";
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
      {history ? (
        <>
          <Table aria-label="Recent price history">
            <TableHeader>
              <TableRow>
                <TableHead scope="col">Time</TableHead>
                <TableHead scope="col">Store</TableHead>
                <TableHead scope="col">Price</TableHead>
                <TableHead scope="col">Status</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {history.items.map((price) => (
                <TableRow key={text(price.id)}>
                  <TableCell>{time(price.recorded_at)}</TableCell>
                  <TableCell>{price.store}</TableCell>
                  <TableCell>{money(price.price, currency)}</TableCell>
                  <TableCell>
                    {price.result_status ? (
                      <StatusBadge tone={price.result_status === "Success" ? "success" : "error"}>
                        {price.result_status}
                      </StatusBadge>
                    ) : "—"}
                  </TableCell>
                </TableRow>
              ))}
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
