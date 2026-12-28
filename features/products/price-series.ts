import type { PricePoint, Product } from "./types";

export function lowestRecordedPrice(points: PricePoint[]): number | null {
  let lowest: number | null = null;
  for (const point of points) {
    const price = Number(point.price);
    if (Number.isFinite(price) && price > 0) lowest = Math.min(lowest ?? price, price);
  }
  return lowest;
}

export function priceSeries(points: PricePoint[], currentPrice: Product["current_price"], now: number) {
  const data = points.flatMap(({ recorded_at, price: rawPrice }) => {
    const timestamp = Date.parse(recorded_at);
    const price = Number(rawPrice);
    if (!Number.isFinite(timestamp) || !Number.isFinite(price) || !String(rawPrice).trim()) return [];
    return [{ timestamp, price }];
  });

  // Keep the last real observation separate from the chart-only endpoint.
  const latest = data.at(-1);
  if (latest && latest.timestamp < now && currentPrice != null && Number(currentPrice) === latest.price) {
    data.push({ timestamp: now, price: latest.price });
  }
  return { data, latest };
}
