export type Row = Record<string, string | number | null>;

export type ProductCardData = { item: Row; belowTarget: boolean; changePercent: string | null };

export type ProductListData = {
  items: ProductCardData[];
  counts: Record<"active" | "archived" | "below" | "drops" | "increases", number>;
};

export type ItemDetails = {
  item: Row;
  sources: Row[];
  archivedSources: Row[];
  bestHistory: Row[];
  history: Row[];
};

export type RunsData = { runs: Row[]; selectedId?: string; results: Row[] };
export type Capabilities = { scheduler: boolean };
