import type { PriceAlert } from "@/features/notifications/types";
import type { ItemSource, PriceEntry, ProductSettings } from "@/features/products/types";
import type { ScrapeResult } from "@/features/runs/types";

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
  quantity?: number;
  unit?: string;
  archived?: boolean;
  suspicious?: boolean;
};

const samples: Sample[] = [
  { id: "coffee", name: "House Blend Coffee", store: "Harbor Grocer", target: 120, prices: [119, 129, 139, 125, 145], quantity: 0.5, unit: "kg" },
  { id: "headphones", name: "Aero Wireless Headphones", store: "Northline Audio", target: 1299, prices: [1499, 1399, 1499, 1599, 1699] },
  { id: "keyboard", name: "Studio Mechanical Keyboard", store: "Metro Tech", target: 900, prices: [99, 949, 979, 979, 999], suspicious: true },
  { id: "monitor", name: "27-inch Studio Monitor", store: "Metro Tech", target: 2400, prices: [2499, 2699, null, 2799, 2899] },
  { id: "lamp", name: "Pivot Desk Lamp", store: "Form & Field", target: 450, prices: [449, 449, 479, 499, 499] },
  { id: "scale", name: "Digital Kitchen Scale", store: "Form & Field", target: 180, prices: [189, 199, 215], archived: true },
];

export const products = new Map<string, DemoProduct>(samples.map((sample) => {
  const { id, name, store, target, prices, quantity = 1, unit = "item", archived, suspicious } = sample;
  const sourceId = `${id}-source`;
  const item: ProductSettings = {
    id, name, currency: "SEK", unit, comparison_quantity: quantity,
    target_price: target, target_unit_price: target / quantity,
    tracking_enabled: archived ? 0 : 1, archived_at: archived ? sampleTime(10) : null,
  };
  const source: ItemSource = { id: sourceId, store, url: `https://shop.example/${id}`, archived_at: null };
  const history: DemoPrice[] = prices.flatMap((price, index) => {
    if (price === null) return [];
    const flagged = suspicious && index === 0;
    return [{
      id: `${id}-price-${index}`, source_id: sourceId, store, price, quantity,
      unit_price: price / quantity, recorded_at: sampleTime((archived ? 12 : 1) + index * 2),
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
