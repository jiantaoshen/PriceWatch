import { useApi } from "@/lib/api";
import type { ItemDetails, ProductListData } from "./types";

export function useProducts(query: { filter: string; q: string; sort: string; page: string }) {
  return useApi<ProductListData>(`/api/products?${new URLSearchParams(query)}`);
}

export function useProduct(id: string) {
  return useApi<ItemDetails>(`/api/items/${encodeURIComponent(id)}`);
}
