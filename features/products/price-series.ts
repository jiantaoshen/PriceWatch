import type { PricePoint, Product } from "./types";

export function priceSeries(points: PricePoint[], currentPrice: Product["current_unit_price"], now: number) {
  const data = points.flatMap(({ recorded_at, unit_price }) => {
    const timestamp = Date.parse(recorded_at);
    const price = Number(unit_price);
    if (!Number.isFinite(timestamp) || !Number.isFinite(price) || !String(unit_price).trim()) return [];
    return [{ timestamp, price }];
  });

  // Keep the last real observation separate from the chart-only endpoint.
  const latest = data.at(-1);
  if (latest && latest.timestamp < now && currentPrice != null && Number(currentPrice) === latest.price) {
    data.push({ timestamp: now, price: latest.price });
  }
  return { data, latest };
}
