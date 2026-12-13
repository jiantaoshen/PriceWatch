import { useSearchParams } from "react-router-dom";
import { AddItemFormula } from "../../components/items/itemformula";
import { LoadState } from "../../components/load-state";
import { PageHeading } from "../../components/page-heading";
import { ProductList } from "../../components/items/product-list";
import { useApi } from "../../lib/api";
import type { ProductListData } from "../../lib/contracts";

export default function Home() {
  const [params] = useSearchParams();
  const filter = params.get("filter") ?? "active";
  const search = params.get("q") ?? "";
  const sort = params.get("sort") ?? "name";
  const state = useApi<ProductListData>(`/api/products?${new URLSearchParams({ filter, q: search, sort })}`);

  return (
    <>
      <PageHeading
        title="Products"
        description="Compare normalized prices, watch targets, and keep archived items for later."
      />
      <AddItemFormula />
      {state?.data ? (
        <ProductList filter={filter} search={search} sort={sort} data={state.data} />
      ) : (
        <LoadState error={state?.error} />
      )}
    </>
  );
}
