import { Link, useParams, useSearchParams } from "react-router";
import { ItemFormula } from "../../components/items/itemformula";
import { LoadState } from "../../components/load-state";
import { MutationForm } from "../../components/items/mutation-form";
import { PriceChart } from "../../components/items/price-chart";
import { TablePagination } from "../../components/table-pagination";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "../../components/ui/table";
import { useApi } from "../../lib/api";
import type { ItemDetails, Page, Row } from "../../lib/contracts";
import { money, text, time } from "../../lib/format";
import { isDemo } from "../../lib/mode";
import { cx, ui } from "../../lib/ui";

export default function ItemPage() {
  const { id = "" } = useParams();
  const state = useApi<ItemDetails>(`/api/items/${encodeURIComponent(id)}`);
  if (!state?.data) return <LoadState error={state?.error} />;
  const { item, sources, bestHistory } = state.data;
  const currency = text(item.currency);

  return (
    <>
      <header className={ui.pageHeading}>
        <div>
          <p className={ui.eyebrow}>ITEM DETAILS</p>
          <h1 className={ui.pageTitle}>{text(item.name)}</h1>
          <p className={ui.subtitle}>Current lowest price: {money(item.current_price, currency)}</p>
        </div>
        <Link className={ui.secondaryButton} to="/product">
          Back to list
        </Link>
      </header>

      {item.archived_at && (
        <MutationForm
          endpoint="/api/mutations/restore-item"
          className={cx(ui.note, ui.infoNote, "flex flex-wrap items-center justify-between gap-3")}
        >
          <span>This item is archived.</span>
          <input type="hidden" name="id" value={id} />
          <button type="submit" className={ui.button}>
            Restore item (tracking remains off)
          </button>
        </MutationForm>
      )}

      <ItemFormula id={id} item={item} sources={sources} />

      <section className={ui.panel}>
        <h2 className={ui.sectionTitle}>Lowest Price History</h2>
        <PriceChart
          points={bestHistory}
          target={item.target_unit_price}
          currency={currency}
        />
      </section>

      <ItemPriceHistory id={id} currency={currency} />
    </>
  );
}

function ItemPriceHistory({ id, currency }: { id: string; currency: string }) {
  const [params] = useSearchParams();
  const page = params.get("page") ?? "1";
  const state = useApi<Page<Row>>(`/api/items/${encodeURIComponent(id)}/history?${new URLSearchParams({ page })}`);
  const history = state?.data;

  return (
    <section className={ui.panel}>
      <h2 className={ui.sectionTitle}>Recent Price History</h2>
      <p className={cx(ui.small, "mb-3")}>
        {isDemo
          ? "Try deleting a suspicious price to exclude it from the current lowest price and chart."
          : "Suspicious prices are recorded automatically and can trigger a target-price notification. Excluding one keeps an audit record, but removes it from the current lowest-price calculation and valid-price chart. Manual price entries remain optional."}
      </p>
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
                <TableHead scope="col">Action</TableHead>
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
                        <span className={cx(ui.tag, ui.tagNeutral)} title={`Excluded at ${time(price.excluded_at)}`}>
                          Excluded
                        </span>
                      ) : suspicious ? (
                        <span className={cx(ui.tag, ui.tagWarn)} title={text(price.suspicious_reason)}>
                          Suspicious
                        </span>
                      ) : (
                        <span className={cx(ui.tag, ui.tagGood)}>Normal</span>
                      )}
                    </TableCell>
                    <TableCell>
                      {suspicious && !excluded && (
                        <MutationForm endpoint="/api/mutations/exclude-price">
                          <input type="hidden" name="item_id" value={id} />
                          <input type="hidden" name="price_id" value={text(price.id)} />
                          <input type="hidden" name="page" value={history.page} />
                          <button
                            className={ui.dangerButton}
                            type="submit"
                            title="Soft-delete this suspicious price; the record remains for audit."
                          >
                            Delete
                          </button>
                        </MutationForm>
                      )}
                    </TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
          {history.items.length === 0 && <p className={cx(ui.muted, "mt-3")}>No price history yet.</p>}
          <TablePagination pagination={history} label="Price history pagination" />
        </>
      ) : (
        <LoadState error={state?.error} />
      )}
    </section>
  );
}
