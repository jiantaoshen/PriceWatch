import type { DecimalValue, Page, RecordId } from "@/lib/contracts";

interface RunCounts {
  successful: number;
  failed: number;
  suspicious: number;
}

export interface ScrapeRun extends RunCounts {
  id: string;
  started_at: string;
  finished_at: string | null;
  status: string;
  total_items: number;
}

export interface ScrapeResult {
  id: RecordId;
  name: string;
  store: string | null;
  observed_at: string;
  result_status: string;
  scraped_price: DecimalValue | null;
  error: string | null;
  suspicious_reason: string | null;
}

export interface RunsData {
  runs: Page<ScrapeRun>;
  selectedId?: string;
  results?: Page<ScrapeResult>;
  stats: RunCounts & { total: number };
}
