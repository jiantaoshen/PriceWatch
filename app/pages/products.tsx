import { useSearchParams } from "react-router";
import { AddItemPanel } from "@/features/products/components/item-form";
import { LoadState } from "@/components/load-state";
import { ProductFilters, ProductList } from "@/features/products/components/product-list";
import { PageHeading } from "@/components/ui/typography";
import { useProducts } from "@/features/products/api";

export function Products() {
  const [params] = useSearchParams();
  const state = useProducts(params);

  return (
    <>
      <PageHeading title="Products" description="Compare normalized prices, watch targets, and keep archived items for later." />
      <AddItemPanel />
      <ProductFilters />
      {state?.data ? (
        <ProductList data={state.data} />
      ) : (
        <LoadState error={state?.error} />
      )}
    </>
  );
}
