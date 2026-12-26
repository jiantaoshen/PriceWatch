import type { PriceAlert } from "@/features/notifications/types";
import type { ItemSource, PriceEntry, ProductSettings } from "@/features/products/types";
import type { ScrapeResult } from "@/features/runs/types";
import { catalog, productUrl } from "./catalog";

type DemoPrice = PriceEntry & { source_id: string };

export type DemoProduct = {
  item: ProductSettings;
  sources: ItemSource[];
  history: DemoPrice[];
};

const day = 86_400_000;
const today = Date.parse(`${new Date().toISOString().slice(0, 10)}T00:00:00Z`);
const sampleTime = (daysAgo: number) => new Date(today - daysAgo * day).toISOString();

type Sample = {
  id: string;
  name: string;
  store: string;
  target: number;
  prices: (number | null)[];
  daysAgo?: number[];
  quantity?: number;
  unit?: string;
  archived?: boolean;
  suspicious?: boolean;
};

const samples: Sample[] = [
  { ...catalog.coffee, prices: [119, 129, 139, 125, 145] },
  {
    ...catalog.headphones,
    prices: [1499, 1399, 1499, 1599, 1699, 1549, 1799, 1699, 1899],
    daysAgo: [1, 3, 5, 7, 9, 22, 46, 75, 120],
  },
  { ...catalog.keyboard, prices: [99, 949, 979, 979, 999], suspicious: true },
  { ...catalog.monitor, prices: [2499, 2699, null, 2799, 2899] },
  { ...catalog.lamp, prices: [449, 449, 479, 499, 499] },
  { ...catalog.scale, prices: [189, 199, 215], archived: true },
];

export const products = new Map<string, DemoProduct>(samples.map((sample) => {
  const { id, name, store, target, prices, quantity = 1, unit = "item", archived, suspicious } = sample;
  const sourceId = `${id}-source`;
  const item: ProductSettings = {
    id, name, currency: "SEK", unit, comparison_quantity: quantity,
    target_price: target, target_unit_price: target / quantity,
    tracking_enabled: archived ? 0 : 1, archived_at: archived ? sampleTime(10) : null,
  };
  const source: ItemSource = { id: sourceId, store, url: productUrl(sample), archived_at: null };
  const history: DemoPrice[] = prices.flatMap((price, index) => {
    if (price === null) return [];
    const flagged = suspicious && index === 0;
    return [{
      id: `${id}-price-${index}`, source_id: sourceId, store, price, quantity,
      unit_price: price / quantity, recorded_at: sampleTime(sample.daysAgo?.[index] ?? (archived ? 12 : 1) + index * 2),
      origin: "Scraped", result_status: flagged ? "Suspicious" : "Success",
      suspicious_reason: flagged ? "Price dropped more than 80% from the previous observation." : null,
      excluded: 0, excluded_at: null,
    }];
  });
  return [id, { item, sources: [source], history }];
}));

function summarizeRun(id: string, startedAt: string, results: ScrapeResult[]) {
  const successful = results.filter((result) => result.result_status === "Success").length;
  const failed = results.filter((result) => result.result_status === "Failed").length;
  const suspicious = results.filter((result) => result.result_status === "Suspicious").length;
  return {
    run: { id, started_at: startedAt, finished_at: startedAt, total_items: results.length,
      status: failed ? "Partial" : "Success", successful, failed, suspicious },
    results: results.sort((a, b) => String(a.name).localeCompare(String(b.name))),
  };
}

export const runs = [0, 1, 2].map((index) => {
  const startedAt = sampleTime(1 + index * 2);
  const results: ScrapeResult[] = samples.filter((sample) => !sample.archived).map((sample) => {
    const observation = products.get(sample.id)?.history.find((price) => price.recorded_at === startedAt);
    return {
      id: `${sample.id}-result-${index}`, name: sample.name, store: sample.store, observed_at: startedAt,
      result_status: observation?.result_status ?? "Failed",
      scraped_price: observation?.price ?? null, error: observation ? null : "Product page timed out.",
      suspicious_reason: observation?.suspicious_reason ?? null,
    };
  });
  return summarizeRun(`sample-run-${index + 1}`, startedAt, results);
});

export const alerts: PriceAlert[] = ["keyboard", "coffee", "lamp"].map((id) => {
  const { item, history } = products.get(id)!;
  const { unit_price, recorded_at } = history[0];
  return {
    id: `${id}-alert`, name: item.name, currency: item.currency,
    unit_price, target_unit_price: item.target_unit_price!, status: "Sent", error: null,
    created_at: recorded_at, sent_at: recorded_at,
  };
});
