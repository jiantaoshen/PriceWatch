import { useApi } from "@/lib/api";
import type { ItemDetails, ProductListData } from "./types";

export function useProducts(params: URLSearchParams) {
  return useApi<ProductListData>(`/api/products?${params}`);
}

export function useProduct(id: string) {
  return useApi<ItemDetails>(`/api/items/${encodeURIComponent(id)}`);
}
