import { useSearchParams } from "react-router-dom";
import { LoadState } from "../../components/load-state";
import { ProductList } from "../../components/product-list";
import { useApi } from "../../lib/api";
import type { ProductListData } from "../../lib/contracts";

export default function Home() {
  const [params] = useSearchParams();
  const filter = params.get("filter") ?? "active";
  const search = params.get("q") ?? "";
  const sort = params.get("sort") ?? "name";
  const state = useApi<ProductListData>(`/api/products?${new URLSearchParams({ filter, q: search, sort })}`);
  if (!state?.data) return <LoadState error={state?.error} />;
  return <ProductList filter={filter} search={search} sort={sort} data={state.data} />;
}
