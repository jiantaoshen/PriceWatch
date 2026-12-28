import type { DecimalValue, Page } from "@/lib/contracts";

export interface ProductSettings {
  id: string;
  name: string;
  currency: string;
  target_price: DecimalValue | null;
  archived_at: string | null;
}

interface Prices {
  current_price: DecimalValue | null;
  previous_price: DecimalValue | null;
  lowest_price: DecimalValue | null;
}

export type ProductSummary = ProductSettings & Prices & {
  store: string | null;
};

export type Product = ProductSummary & {
  url: string | null;
  note: string | null;
  listing_revision: number;
};

export interface PricePoint {
  recorded_at: string;
  price: DecimalValue;
}

export type ProductListData = Page<{
  item: ProductSummary;
  belowTarget: boolean;
  changePercent: string | null;
}> & {
  counts: Record<"active" | "archived" | "below" | "drops" | "increases", number>;
};

export interface ItemDetails {
  item: Product;
  bestHistory: PricePoint[];
}
