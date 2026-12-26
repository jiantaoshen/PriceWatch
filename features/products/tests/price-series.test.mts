import assert from "node:assert/strict";
import test from "node:test";
import { priceSeries } from "../price-series.ts";

const now = Date.parse("2026-10-10T12:00:00Z");
const day = 86_400_000;

function point(timestamp: number, price: number | string) {
  return { recorded_at: new Date(timestamp).toISOString(), unit_price: price };
}

test("the chart keeps the full history and skips malformed observations without shifting timestamps", () => {
  const first = now - 365 * day;
  const history = [
    point(first, "15.25"),
    { recorded_at: "invalid", unit_price: 10 },
    point(now, " "),
    point(now, "invalid"),
    point(now, 12),
  ];
  assert.deepEqual(priceSeries(history), [
    { timestamp: first, price: 15.25 },
    { timestamp: now, price: 12 },
  ]);
});

test("the chart keeps a lone old price and handles empty history", () => {
  const timestamp = now - 365 * day;
  assert.deepEqual(priceSeries([point(timestamp, 12)]), [{ timestamp, price: 12 }]);
  assert.deepEqual(priceSeries([]), []);
});
