import { useSearchParams } from "react-router-dom";
import { AddItemFormula } from "../../components/items/itemformula";
import { LoadState } from "../../components/load-state";
import { ProductList } from "../../components/items/product-list";
import { useApi } from "../../lib/api";
import type { ProductListData } from "../../lib/contracts";
import { ui } from "../../lib/ui";

export default function Home() {
  const [params] = useSearchParams();
  const filter = params.get("filter") ?? "active";
  const search = params.get("q") ?? "";
  const sort = params.get("sort") ?? "name";
  const page = params.get("page") ?? "1";
  const state = useApi<ProductListData>(`/api/products?${new URLSearchParams({ filter, q: search, sort, page })}`);

  return (
    <>
      <header className="mb-6">
        <h1 className={ui.pageTitle}>Products</h1>
        <p className={ui.subtitle}>Compare normalized prices, watch targets, and keep archived items for later.</p>
      </header>
      <AddItemFormula />
      {state?.data ? (
        <ProductList filter={filter} search={search} sort={sort} data={state.data} />
      ) : (
        <LoadState error={state?.error} />
      )}
    </>
  );
}
