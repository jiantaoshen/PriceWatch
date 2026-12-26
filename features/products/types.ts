import type { DecimalValue, Page, RecordId } from "@/lib/contracts";

export interface ProductSettings {
  id: string;
  name: string;
  currency: string;
  target_price: DecimalValue | null;
  tracking_enabled: number;
  archived_at: string | null;
}

interface Prices {
  current_price: DecimalValue | null;
  previous_price: DecimalValue | null;
}

export type Product = ProductSettings & Prices;

export type ProductSummary = Product & {
  sources: number;
  current_stores: string | null;
};

export interface ItemSource {
  id: RecordId;
  store: string;
  url: string | null;
  note?: string | null;
  archived_at: string | null;
}

export interface PricePoint {
  recorded_at: string;
  price: DecimalValue;
}

export interface PriceEntry extends PricePoint {
  id: RecordId;
  store: string;
  origin: string;
  result_status: string | null;
  suspicious_reason: string | null;
  excluded: number;
  excluded_at: string | null;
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
  sources: ItemSource[];
  archivedSources: ItemSource[];
  bestHistory: PricePoint[];
}
