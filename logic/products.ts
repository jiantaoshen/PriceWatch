import type { ProductListData } from "../lib/contracts.ts";
import { one, withDb } from "./db.ts";
import { queryPage } from "./pagination.ts";

const currentPrice = "CAST(current_unit_price AS REAL)";
const targetPrice = "CAST(target_unit_price AS REAL)";
const previousPrice = "CAST(previous_unit_price AS REAL)";
const belowTarget = `${currentPrice} <= ${targetPrice}`;
const priceDrop = `${currentPrice} < ${previousPrice}`;
const priceIncrease = `${currentPrice} > ${previousPrice}`;

export function products(filter: string, search: string, sort: string, page: string | null): ProductListData {
  const active = "archived_at IS NULL";
  const filterCondition =
    filter === "archived" ? "archived_at IS NOT NULL"
    : filter === "below" ? `${active} AND ${belowTarget}`
    : filter === "drops" ? `${active} AND ${priceDrop}`
    : filter === "increases" ? `${active} AND ${priceIncrease}`
    : active;
  const nameOrder = "lowercase(name), name, id";
  const order =
    sort === "price" ? `current_unit_price IS NULL, ${currentPrice}, ${nameOrder}`
    : sort === "gap" ? `current_unit_price IS NULL, ${currentPrice} - COALESCE(${targetPrice}, 0), ${nameOrder}`
    : nameOrder;
  const query = search.toLowerCase();

  return withDb((db) => {
    db.function("lowercase", { deterministic: true }, (value) => String(value ?? "").toLowerCase());
    const counts = one(db, `
      SELECT COUNT(*) FILTER (WHERE ${active}) AS active,
        COUNT(*) FILTER (WHERE archived_at IS NOT NULL) AS archived,
        COUNT(*) FILTER (WHERE ${active} AND ${belowTarget}) AS below,
        COUNT(*) FILTER (WHERE ${active} AND ${priceDrop}) AS drops,
        COUNT(*) FILTER (WHERE ${active} AND ${priceIncrease}) AS increases
      FROM tracked_items`)!;

    const result = queryPage(db, page, `
      SELECT * FROM (
        SELECT i.id,i.name,i.currency,i.unit,i.current_price,i.current_unit_price,
          i.previous_unit_price,i.target_price,i.target_unit_price,i.tracking_enabled,i.archived_at,
          (SELECT COUNT(*) FROM item_sources s WHERE s.item_id=i.id AND s.archived_at IS NULL) AS sources,
          (SELECT GROUP_CONCAT(s.store, ', ') FROM item_sources s
           JOIN price_history p ON p.id=(
             SELECT h.id FROM price_history h
             LEFT JOIN scrape_results r ON r.id=h.scrape_result_id
             WHERE h.source_id=s.id AND COALESCE(r.review_status,'')!='Rejected'
             ORDER BY h.recorded_at DESC,h.id DESC LIMIT 1)
           WHERE s.item_id=i.id AND s.archived_at IS NULL
             AND CAST(p.unit_price AS REAL)=CAST(i.current_unit_price AS REAL)) AS current_stores
        FROM tracked_items i WHERE ${filterCondition}
      )
      WHERE ?='' OR INSTR(lowercase(name || ' ' || COALESCE(current_stores, '')), ?)>0
      ORDER BY ${order}`,
      query,
      query,
    );

    return {
      ...result,
      counts: {
        active: Number(counts.active),
        archived: Number(counts.archived),
        below: Number(counts.below),
        drops: Number(counts.drops),
        increases: Number(counts.increases),
      },
      items: result.items.map((item) => {
        const current = item.current_unit_price == null ? null : Number(item.current_unit_price);
        const previous = item.previous_unit_price == null ? null : Number(item.previous_unit_price);
        return {
          item,
          belowTarget: current != null && item.target_unit_price != null && current <= Number(item.target_unit_price),
          changePercent: current != null && previous != null && previous > 0
            ? (((current - previous) / previous) * 100).toFixed(1) : null,
        };
      }),
    };
  });
}
