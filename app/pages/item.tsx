import { lazy, Suspense } from "react";
import { Link, useParams } from "react-router";
import { useProduct } from "@/features/products/api";
import { ItemPriceHistory } from "@/features/products/components/item-price-history";
import { ItemForm } from "@/features/products/components/item-form";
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

  return (
    <>
      <PageHeading
        eyebrow="ITEM DETAILS"
        title={text(item.name)}
        description={<>Current lowest price: {money(item.current_price, currency)}</>}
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
          <span>This item is archived.</span>
          <input type="hidden" name="id" value={id} />
          <Button type="submit" variant="brand" size="compact">
            Restore item (tracking remains off)
          </Button>
        </Alert>
      )}

      <ItemForm id={id} item={item} sources={sources} />

      <Card variant="panel" render={<section />}>
        <Suspense fallback={<div className="h-72 animate-pulse rounded-lg bg-soft" aria-label="Loading chart" />}>
          <PriceChart
            points={bestHistory}
            currentPrice={item.archived_at ? null : item.current_unit_price}
            target={item.target_unit_price}
            currency={currency}
          />
        </Suspense>
      </Card>

      <ItemPriceHistory id={id} currency={currency} />
    </>
  );
}
