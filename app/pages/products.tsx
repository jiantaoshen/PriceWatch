import { useSearchParams } from "react-router";
import { AddItemPanel } from "@/features/products/components/item-form";
import { LoadState } from "@/components/load-state";
import { ProductFilters, ProductList } from "@/features/products/components/product-list";
import { useProducts } from "@/features/products/api";

export function Products() {
  const [params] = useSearchParams();
  const state = useProducts(params);

  return (
    <>
      <header className="mb-6">
        <h1 className="mb-2 text-3xl font-semibold tracking-tight text-ink">Products</h1>
        <p className="max-w-3xl text-sm/6 text-muted-foreground">
          Compare normalized prices, watch targets, and keep archived items for later.
        </p>
      </header>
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
