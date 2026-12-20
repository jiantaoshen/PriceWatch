import { useApi } from "@/lib/api";
import type { Page } from "@/lib/contracts";
import type { ItemDetails, PriceEntry, ProductListData } from "./types";

export function useProducts(query: { filter: string; q: string; sort: string; page: string }) {
  return useApi<ProductListData>(`/api/products?${new URLSearchParams(query)}`);
}

export function useProduct(id: string) {
  return useApi<ItemDetails>(`/api/items/${encodeURIComponent(id)}`);
}

export function usePriceHistory(id: string, page: string) {
  return useApi<Page<PriceEntry>>(`/api/items/${encodeURIComponent(id)}/history?${new URLSearchParams({ page })}`);
}
