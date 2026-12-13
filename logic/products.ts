import type { ProductListData, Row } from "../lib/contracts.ts";
import { listItems } from "./queries.ts";

function isBelowTarget(item: Row): boolean {
  return item.current_unit_price != null && item.target_unit_price != null
    && Number(item.current_unit_price) <= Number(item.target_unit_price);
}

function isPriceDrop(item: Row): boolean {
  return item.current_unit_price != null && item.previous_unit_price != null
    && Number(item.current_unit_price) < Number(item.previous_unit_price);
}

function isPriceIncrease(item: Row): boolean {
  return item.current_unit_price != null && item.previous_unit_price != null
    && Number(item.current_unit_price) > Number(item.previous_unit_price);
}

export function products(filter: string, search: string, sort: string): ProductListData {
  const all = listItems();
  const active = all.filter((item) => !item.archived_at);
  const counts = {
    active: active.length,
    archived: all.length - active.length,
    below: active.filter(isBelowTarget).length,
    drops: active.filter(isPriceDrop).length,
    increases: active.filter(isPriceIncrease).length,
  };
  const selected = filter === "archived" ? all.filter((item) => item.archived_at) : active;
  const rule = filter === "below" ? isBelowTarget : filter === "drops" ? isPriceDrop
    : filter === "increases" ? isPriceIncrease : undefined;
  const query = search.toLowerCase();
  const items = (rule ? selected.filter(rule) : selected).filter((item) =>
    `${item.name ?? ""} ${item.current_stores ?? ""}`.toLowerCase().includes(query),
  );
  items.sort((a, b) => {
    if (sort === "price") {
      return Number(a.current_unit_price ?? Infinity) - Number(b.current_unit_price ?? Infinity);
    }
    if (sort === "gap") {
      return Number(a.current_unit_price ?? Infinity) - Number(a.target_unit_price ?? 0)
        - (Number(b.current_unit_price ?? Infinity) - Number(b.target_unit_price ?? 0));
    }
    return String(a.name ?? "").localeCompare(String(b.name ?? ""));
  });
  return {
    counts,
    items: items.map((item) => {
      const current = item.current_unit_price == null ? null : Number(item.current_unit_price);
      const previous = item.previous_unit_price == null ? null : Number(item.previous_unit_price);
      return {
        item,
        belowTarget: isBelowTarget(item),
        changePercent: current != null && previous != null && previous > 0
          ? (((current - previous) / previous) * 100).toFixed(1) : null,
      };
    }),
  };
}
