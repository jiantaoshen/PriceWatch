import { Link, useParams } from "react-router-dom";
import { ItemFormula } from "../../components/items/itemformula";
import { LoadState } from "../../components/load-state";
import { MutationForm } from "../../components/items/mutation-form";
import { PriceChart } from "../../components/items/price-chart";
import { useApi } from "../../lib/api";
import type { ItemDetails } from "../../lib/contracts";
import { money, text, time } from "../../lib/format";
import { cx, ui } from "../../lib/ui";

export default function ItemPage() {
  const { id = "" } = useParams();
  const state = useApi<ItemDetails>(`/api/items/${encodeURIComponent(id)}`);
  if (!state?.data) return <LoadState error={state?.error} />;
  const { item, sources, history, bestHistory } = state.data;
  const currency = text(item.currency);

  return (
    <>
      <header className={ui.pageHeading}>
        <div>
          <p className={ui.eyebrow}>ITEM DETAILS</p>
          <h1 className={ui.pageTitle}>{text(item.name)}</h1>
          <p className={ui.subtitle}>Current lowest price: {money(item.current_price, currency)}</p>
        </div>
        <Link className={ui.secondaryButton} to="/">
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

      <section className={ui.panel}>
        <h2 className={ui.sectionTitle}>Recent Price History</h2>
        <p className={cx(ui.small, "mb-3")}>
          Suspicious prices are recorded automatically and can trigger a target-price
          notification. Excluding one keeps an audit record, but removes it from
          the current lowest-price calculation and valid-price chart.
          Manual price entries remain optional.
        </p>
        <div className={ui.tableWrap}>
          <table className={ui.table}>
            <thead>
              <tr>
                <th className={ui.th}>Time</th>
                <th className={ui.th}>Store</th>
                <th className={ui.th}>Price</th>
                <th className={ui.th}>Quantity</th>
                <th className={ui.th}>Unit Price</th>
                <th className={ui.th}>Method</th>
                <th className={ui.th}>Status</th>
                <th className={ui.th}>Action</th>
              </tr>
            </thead>
            <tbody>
              {history.map((price) => {
                const excluded = Boolean(price.excluded);
                const suspicious = price.result_status === "Suspicious";

                return (
                  <tr
                    key={text(price.id)}
                    className={excluded ? "bg-slate-50 text-muted-foreground" : undefined}
                  >
                    <td className={ui.td}>{time(price.recorded_at)}</td>
                    <td className={ui.td}>{price.store}</td>
                    <td className={cx(ui.td, excluded && "line-through")}>
                      {money(price.price, currency)}
                    </td>
                    <td className={ui.td}>{price.quantity}</td>
                    <td className={cx(ui.td, excluded && "line-through")}>
                      {money(price.unit_price, currency)}
                    </td>
                    <td className={ui.td}>{price.origin}</td>
                    <td className={ui.td}>
                      {excluded ? (
                        <span
                          className={cx(ui.tag, ui.tagNeutral)}
                          title={`Excluded at ${time(price.excluded_at)}`}
                        >
                          Excluded
                        </span>
                      ) : suspicious ? (
                        <span
                          className={cx(ui.tag, ui.tagWarn)}
                          title={text(price.suspicious_reason)}
                        >
                          Suspicious
                        </span>
                      ) : (
                        <span className={cx(ui.tag, ui.tagGood)}>
                          Normal
                        </span>
                      )}
                    </td>
                    <td className={ui.td}>
                      {suspicious && !excluded && (
                        <MutationForm endpoint="/api/mutations/exclude-price">
                          <input type="hidden" name="item_id" value={id} />
                          <input
                            type="hidden"
                            name="price_id"
                            value={text(price.id)}
                          />
                          <button
                            className={ui.dangerButton}
                            type="submit"
                            title="Soft-delete this suspicious price; the record remains for audit."
                          >
                            Delete
                          </button>
                        </MutationForm>
                      )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
        {history.length === 0 && (
          <p className={cx(ui.muted, "mt-3")}>No price history yet.</p>
        )}
      </section>
    </>
  );
}
