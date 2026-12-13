import { Link, useParams } from "react-router-dom";
import { LoadState } from "../../components/load-state";
import { MutationForm } from "../../components/mutation-form";
import { PageHeading } from "../../components/page-heading";
import { PriceChart } from "../../components/price-chart";
import { useApi } from "../../lib/api";
import type { ItemDetails } from "../../lib/contracts";
import { money, text, time } from "../../lib/format";
import { cx, ui } from "../../lib/ui";
import { ChevronDown } from "lucide-react"
import {
  Collapsible,
  CollapsibleContent,
  CollapsibleTrigger,
} from "@/components/ui/collapsible"

export default function ItemPage() {
  const { id = "" } = useParams();
  const state = useApi<ItemDetails>(`/api/items/${encodeURIComponent(id)}`);
  if (!state?.data) return <LoadState error={state?.error} />;
  const { item, sources, history, bestHistory } = state.data;
  const currency = text(item.currency);
  const hasMultipleSources = sources.length > 1;
  const currentSource = sources.length === 1 ? sources[0] : undefined;

  return (
    <>
      <PageHeading
        eyebrow="ITEM DETAILS"
        title={text(item.name)}
        description={`Current lowest price: ${money(item.current_price, currency)}`}
        action={
          <Link className={ui.secondaryButton} to="/">
            Back to list
          </Link>
        }
      />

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

    <Collapsible className="mb-5 overflow-hidden rounded-xl border border-line bg-white">
    <CollapsibleTrigger
      type="button"
      className="group flex min-h-12 w-full cursor-pointer items-center gap-3 px-4 text-left font-semibold hover:bg-soft focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-brand"
    >
      <ChevronDown
        aria-hidden="true"
        className="size-4 shrink-0 transition-transform group-data-panel-open:rotate-180"
      />
      <span className="shrink-0">Item Settings</span>
      {currentSource && (
        <span className="ml-auto min-w-0 truncate text-sm font-normal text-muted">
          {currentSource.store}
        </span>
      )}
    </CollapsibleTrigger>

  <CollapsibleContent keepMounted className="border-t border-line p-4">
        <MutationForm className={ui.compactForm} endpoint="/api/mutations/save-item">
            <input type="hidden" name="id" value={id} />
            <label className={ui.label}>
              Name
              <input
                className={ui.field}
                name="name"
                defaultValue={text(item.name)}
                maxLength={500}
                required
              />
            </label>

            <div className={ui.twoColumns}>
              <label className={ui.label}>
                Target Price
                <input
                  className={ui.field}
                  name="target_price"
                  type="number"
                  min="0"
                  step="any"
                  defaultValue={text(item.target_price)}
                />
              </label>

              <label className={ui.label}>
                Currency
                <input
                  className={ui.field}
                  name="currency"
                  defaultValue={currency}
                  maxLength={3}
                  required
                />
              </label>
            </div>

            <div className={ui.twoColumns}>
              <label className={ui.label}>
                Comparison Quantity
                <input
                  className={ui.field}
                  name="comparison_quantity"
                  type="number"
                  min="0.0001"
                  step="any"
                  defaultValue={text(item.comparison_quantity)}
                  required
                />
              </label>
              <label className={ui.label}>
                Unit
                <input
                  className={ui.field}
                  name="unit"
                  defaultValue={text(item.unit)}
                />
              </label>
            </div>

            <label className={ui.checkboxLabel}>
              <input
                className={ui.checkbox}
                name="tracking_enabled"
                type="checkbox"
                defaultChecked={Boolean(item.tracking_enabled)}
              />
              Enable Tracking
            </label>

            {hasMultipleSources ? (
              <p className={ui.muted}>Archive the extra sources below to edit the current source.</p>
            ) : (
              <>
                <input type="hidden" name="current_source_id" value={text(currentSource?.id)} />
                <div className={ui.twoColumns}>
                  <label className={ui.label}>
                    Store Name
                    <input
                      className={ui.field}
                      name="store"
                      defaultValue={text(currentSource?.store)}
                      maxLength={200}
                      required={Boolean(currentSource)}
                    />
                  </label>
                  <label className={ui.label}>
                    Package Quantity
                    <input
                      className={ui.field}
                      name="default_quantity"
                      type="number"
                      min="0.0001"
                      step="any"
                      defaultValue={text(currentSource?.default_quantity)}
                      placeholder="1"
                      required={Boolean(currentSource)}
                    />
                  </label>
                </div>
                <label className={ui.label}>
                  Product URL
                  <input
                    className={ui.field}
                    name="url"
                    type="url"
                    defaultValue={text(currentSource?.url)}
                    maxLength={2048}
                    placeholder="https://..."
                  />
                </label>
                <label className={ui.label}>
                  Notes
                  <input
                    className={ui.field}
                    name="note"
                    defaultValue={text(currentSource?.note)}
                    maxLength={2000}
                  />
                </label>
                <label className={ui.checkboxLabel}>
                  <input
                    className={ui.checkbox}
                    name="scraping_enabled"
                    type="checkbox"
                    defaultChecked={Boolean(currentSource?.scraping_enabled)}
                  />
                  Automatic Scraping (requires URL)
                </label>
                <p className={ui.small}>
                  {currentSource
                    ? "Changing the store or URL archives this source and keeps its price history."
                    : "Enter a store name to add a source."}
                </p>
              </>
            )}

            <div className="flex gap-3">
              <button className={cx(ui.button, "self-start")} type="submit" disabled={Boolean(item.archived_at)}>
                Save Changes
              </button>

              {!item.archived_at && (
              <button className={ui.dangerButton} type="submit">
                Archive Item
              </button>
            )}
            </div>
          </MutationForm>
      </CollapsibleContent>
    </Collapsible>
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
                    className={excluded ? "bg-slate-50 text-muted" : undefined}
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
