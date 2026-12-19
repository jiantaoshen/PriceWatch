import { useSearchParams } from "react-router";
import { AddItemFormula } from "../../components/items/itemformula";
import { LoadState } from "../../components/load-state";
import { ProductList } from "../../components/items/product-list";
import { PageHeading } from "../../components/ui/typography";
import { useApi } from "../../lib/api";
import type { ProductListData } from "../../lib/contracts";

export default function Products() {
  const [params] = useSearchParams();
  const filter = params.get("filter") ?? "active";
  const search = params.get("q") ?? "";
  const sort = params.get("sort") ?? "name";
  const page = params.get("page") ?? "1";
  const state = useApi<ProductListData>(`/api/products?${new URLSearchParams({ filter, q: search, sort, page })}`);

  return (
    <>
      <PageHeading title="Products" description="Compare normalized prices, watch targets, and keep archived items for later." />
      <AddItemFormula />
      {state?.data ? (
        <ProductList filter={filter} search={search} sort={sort} data={state.data} />
      ) : (
        <LoadState error={state?.error} />
      )}
    </>
  );
}
