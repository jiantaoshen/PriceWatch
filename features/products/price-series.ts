import type { PricePoint } from "./types";

export function priceSeries(points: PricePoint[]) {
  return points.flatMap(({ recorded_at, unit_price }) => {
    const timestamp = Date.parse(recorded_at);
    const price = Number(unit_price);
    if (!Number.isFinite(timestamp) || !Number.isFinite(price) || !String(unit_price).trim()) return [];
    return [{ timestamp, price }];
  });
}
