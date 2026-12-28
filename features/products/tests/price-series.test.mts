import assert from "node:assert/strict";
import test from "node:test";
import { lowestRecordedPrice, priceSeries } from "../price-series.ts";

const now = Date.parse("2026-10-10T12:00:00Z");
const day = 86_400_000;

function point(timestamp: number, price: number | string) {
  return { recorded_at: new Date(timestamp).toISOString(), price };
}

test("the lowest recorded price can come from an older observation", () => {
  assert.equal(lowestRecordedPrice([
    point(now - 90 * day, "8.75"),
    point(now - 2 * day, 12),
    point(now - day, "10.0000"),
  ]), 8.75);
});

test("the lowest recorded price is unavailable without a valid observation", () => {
  assert.equal(lowestRecordedPrice([]), null);
  assert.equal(lowestRecordedPrice([
    point(now - 2 * day, ""),
    point(now - day, "invalid"),
    point(now, 0),
  ]), null);
});

test("the chart keeps the full history and skips malformed observations without shifting timestamps", () => {
  const first = now - 365 * day;
  const history = [
    point(first, "15.25"),
    { recorded_at: "invalid", price: 10 },
    point(now, " "),
    point(now, "invalid"),
    point(now, 12),
  ];
  assert.deepEqual(priceSeries(history, 12, now).data, [
    { timestamp: first, price: 15.25 },
    { timestamp: now, price: 12 },
  ]);
});

test("a single unchanged price draws a horizontal line without adding a real observation", () => {
  const timestamp = now - 365 * day;
  const history = [point(timestamp, "12.000000")];
  const { data, latest } = priceSeries(history, 12, now);
  assert.deepEqual(data, [{ timestamp, price: 12 }, { timestamp: now, price: 12 }]);
  assert.deepEqual(latest, { timestamp, price: 12 });
  assert.deepEqual(history, [point(timestamp, "12.000000")]);
});

test("only the final price extends to today after a price change", () => {
  const history = [point(now - 90 * day, 15), point(now - day, 10)];
  assert.deepEqual(priceSeries(history, "10.000000", now).data, [
    { timestamp: now - 90 * day, price: 15 },
    { timestamp: now - day, price: 10 },
    { timestamp: now, price: 10 },
  ]);
});

test("empty, inactive, mismatched and future history gets no extension", () => {
  const history = [point(now - day, 12)];
  assert.deepEqual(priceSeries([], 12, now).data, []);
  assert.equal(priceSeries(history, null, now).data.length, 1);
  assert.equal(priceSeries(history, 10, now).data.length, 1);
  assert.equal(priceSeries([point(now + day, 12)], 12, now).data.length, 1);
});
