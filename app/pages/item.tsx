import { Link, useParams } from "react-router";
import { useProduct } from "@/features/products/api";
import { ItemPriceHistory } from "@/features/products/components/item-price-history";
import { ItemForm } from "@/features/products/components/item-form";
import { LoadState } from "@/components/load-state";
import { MutationForm } from "@/components/mutation-form";
import { PriceChart } from "@/features/products/components/price-chart";
import { Button, buttonVariants } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Alert } from "@/components/ui/feedback";
import { PageHeading, SectionTitle } from "@/components/ui/typography";
import { money, text } from "@/lib/format";

export default function ItemPage() {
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
        <SectionTitle>Lowest Price History</SectionTitle>
        <PriceChart
          points={bestHistory}
          target={item.target_unit_price}
          currency={currency}
        />
      </Card>

      <ItemPriceHistory id={id} currency={currency} />
    </>
  );
}
