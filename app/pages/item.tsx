import { lazy, Suspense } from "react";
import { Link, useParams } from "react-router";
import { useProduct } from "@/features/products/api";
import { ItemForm } from "@/features/products/components/item-form";
import { LoadState } from "@/components/load-state";
import { MutationForm } from "@/components/mutation-form";
import { money, text } from "@/lib/format";

const PriceChart = lazy(async () => ({
  default: (await import("@/features/products/components/price-chart")).PriceChart,
}));

export function ItemPage() {
  const { id = "" } = useParams();
  const state = useProduct(id);
  if (!state?.data) return <LoadState error={state?.error} />;
  const { item, bestHistory } = state.data;
  const currency = text(item.currency);
  const prices = [
    { label: "Current price", value: item.current_price },
    { label: "Previous price", value: item.previous_price },
    { label: "Lowest price", value: item.lowest_price },
  ];

  return (
    <>
      <header className="mb-6 flex flex-col items-start gap-4 md:flex-row md:items-end md:justify-between">
        <div>
          <p className="mb-2 text-[11px] font-bold tracking-widest text-brand">ITEM DETAILS</p>
          <h1 className="mb-2 text-3xl font-semibold tracking-tight text-ink">{text(item.name)}</h1>
        </div>
        <Link to="/product" className="rounded-lg border border-line bg-white px-4 py-2.5 text-[13px] font-semibold text-ink hover:bg-soft focus-visible:outline-brand">
          Back to list
        </Link>
      </header>

      {item.archived_at && (
        <MutationForm
          endpoint="/api/mutations/restore-item"
          className="mb-5 flex flex-wrap items-center justify-between gap-3 rounded-lg border border-line bg-[#f3f7fc] p-4 text-[13px]/6 text-[#344968]"
        >
          <span>This item is archived. Automatic checks are paused.</span>
          <input type="hidden" name="id" value={id} />
          <button type="submit" className="cursor-pointer rounded-lg bg-brand px-4 py-2.5 font-semibold text-white hover:bg-brand-dark focus-visible:outline-brand">
            Restore item
          </button>
        </MutationForm>
      )}

      <ItemForm id={id} item={item} />

      <section aria-label="Price summary" className="mb-5 rounded-xl border bg-white px-2 py-5 sm:px-5">
        <dl className="grid grid-cols-3 divide-x divide-line">
          {prices.map(({ label, value }) => (
            <div key={label} className="min-w-0 px-1 text-center sm:px-4">
              <dt className="text-xs font-medium text-muted-foreground sm:text-sm">{label}</dt>
              <dd className="mt-1 wrap-anywhere text-base font-semibold text-ink tabular-nums sm:text-xl">
                {money(value, currency)}
              </dd>
            </div>
          ))}
        </dl>
      </section>

      <section className="mb-5 rounded-xl border bg-white p-5">
        <Suspense fallback={<div className="h-72 animate-pulse rounded-lg bg-soft" aria-label="Loading chart" />}>
          <PriceChart
            points={bestHistory}
            currentPrice={item.archived_at ? null : item.current_price}
            target={item.target_price}
            currency={currency}
          />
        </Suspense>
      </section>
    </>
  );
}
