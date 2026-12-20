import { useSearchParams } from "react-router";
import { AddItemPanel } from "@/features/products/components/item-form";
import { LoadState } from "@/components/load-state";
import { ProductList } from "@/features/products/components/product-list";
import { PageHeading } from "@/components/ui/typography";
import { useProducts } from "@/features/products/api";

export default function Products() {
  const [params] = useSearchParams();
  const filter = params.get("filter") ?? "active";
  const search = params.get("q") ?? "";
  const sort = params.get("sort") ?? "name";
  const page = params.get("page") ?? "1";
  const state = useProducts({ filter, q: search, sort, page });

  return (
    <>
      <PageHeading title="Products" description="Compare normalized prices, watch targets, and keep archived items for later." />
      <AddItemPanel />
      {state?.data ? (
        <ProductList filter={filter} search={search} sort={sort} data={state.data} />
      ) : (
        <LoadState error={state?.error} />
      )}
    </>
  );
}
