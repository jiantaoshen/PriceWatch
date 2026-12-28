import { lazy, Suspense } from "react";
import { Link, useParams } from "react-router";
import { useProduct } from "@/features/products/api";
import { ItemForm } from "@/features/products/components/item-form";
import { lowestRecordedPrice } from "@/features/products/price-series";
import { LoadState } from "@/components/load-state";
import { MutationForm } from "@/components/mutation-form";
import { Button, buttonVariants } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Alert } from "@/components/ui/feedback";
import { PageHeading } from "@/components/ui/typography";
import { money, text } from "@/lib/format";

const PriceChart = lazy(async () => ({
  default: (await import("@/features/products/components/price-chart")).PriceChart,
}));

export function ItemPage() {
  const { id = "" } = useParams();
  const state = useProduct(id);
  if (!state?.data) return <LoadState error={state?.error} />;
  const { item, sources, bestHistory } = state.data;
  const currency = text(item.currency);
  const prices = [
    { label: "Current price", value: item.current_price },
    { label: "Previous price", value: item.previous_price },
    { label: "Lowest price", value: lowestRecordedPrice(bestHistory) },
  ];

  return (
    <>
      <PageHeading
        eyebrow="ITEM DETAILS"
        title={text(item.name)}
        action={(
          <Link className={buttonVariants({ variant: "secondary-outline", size: "compact" })} to="/product">
            Back to list
          </Link>
        )}
      />

      {item.archived_at && (
        <Alert
          render={<MutationForm endpoint="/api/mutations/restore-item" />}
          className="flex flex-wrap items-center justify-between gap-3"
        >
          <span>This item is archived. Automatic checks are paused.</span>
          <input type="hidden" name="id" value={id} />
          <Button type="submit" variant="brand" size="compact">
            Restore item
          </Button>
        </Alert>
      )}

      <ItemForm id={id} item={item} sources={sources} />

      <Card variant="panel" render={<section />} aria-label="Price summary" className="px-2 sm:px-5">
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
      </Card>

      <Card variant="panel" render={<section />}>
        <Suspense fallback={<div className="h-72 animate-pulse rounded-lg bg-soft" aria-label="Loading chart" />}>
          <PriceChart
            points={bestHistory}
            currentPrice={item.archived_at ? null : item.current_price}
            target={item.target_price}
            currency={currency}
          />
        </Suspense>
      </Card>
    </>
  );
}
