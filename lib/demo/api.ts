import type { Page } from "@/lib/contracts";
import type { ItemDetails, ProductListData, ProductSummary } from "@/features/products/types";
import type { RunsData } from "@/features/runs/types";
import { alerts, products, runs } from "./data";
import type { DemoProduct } from "./data";
import { getDemoSchedule } from "./scheduler";

const pageSize = 10;

function paginate<T>(items: T[], requested: string | null): Page<T> {
  const value = Number(requested);
  const page = Number.isSafeInteger((value - 1) * pageSize) && Number.isInteger(value) && value >= 1 ? value : 1;
  const start = (page - 1) * pageSize;
  return { page, hasNext: start + pageSize < items.length, items: items.slice(start, start + pageSize) };
}

function findProduct(id: string) {
  const product = products.get(id);
  if (!product) throw new Error("Item not found. Demo changes reset on refresh.");
  return product;
}

function describeProduct(product: DemoProduct): ItemDetails & { item: ProductSummary } {
  const sources = product.sources.filter((source) => !source.archived_at);
  const valid = product.history.filter((price) => !price.excluded);
  const active = valid.filter((price) => price.source_id === sources[0]?.id);
  const current = active[0];
  const previous = active.find((price) => price.unit_price !== current?.unit_price);
  return {
    item: {
      ...product.item,
      sources: sources.length,
      current_stores: current?.store ?? null,
      current_price: current?.price ?? null,
      current_unit_price: current?.unit_price ?? null,
      previous_unit_price: previous?.unit_price ?? null,
    },
    sources,
    archivedSources: product.sources.filter((source) => Boolean(source.archived_at)),
    bestHistory: valid.slice(0, 80).reverse(),
  };
}

function productList(params: URLSearchParams): ProductListData {
  const counts = { active: 0, archived: 0, below: 0, drops: 0, increases: 0 };
  const filter = params.get("filter");
  const search = (params.get("q") ?? "").trim().toLowerCase();
  const sort = params.get("sort");
  const items: ProductListData["items"] = [];

  for (const product of products.values()) {
    const { item, sources } = describeProduct(product);
    const archived = Boolean(item.archived_at);
    const current = item.current_unit_price === null ? null : Number(item.current_unit_price);
    const previous = item.previous_unit_price === null ? null : Number(item.previous_unit_price);
    const target = item.target_unit_price === null ? null : Number(item.target_unit_price);
    const belowTarget = current !== null && target !== null && current <= target;
    const drop = current !== null && previous !== null && current < previous;
    const increase = current !== null && previous !== null && current > previous;

    counts[archived ? "archived" : "active"]++;
    if (!archived && belowTarget) counts.below++;
    if (!archived && drop) counts.drops++;
    if (!archived && increase) counts.increases++;

    if (archived !== (filter === "archived") ||
      (filter === "below" && !belowTarget) ||
      (filter === "drops" && !drop) ||
      (filter === "increases" && !increase)) continue;
    if (!`${item.name} ${sources.map((source) => source.store).join(" ")}`.toLowerCase().includes(search)) continue;

    const changePercent = current !== null && previous !== null && previous > 0
      ? (((current - previous) / previous) * 100).toFixed(1) : null;
    items.push({ item, belowTarget, changePercent });
  }

  function sortValue(item: ProductSummary) {
    if (item.current_unit_price === null) return Infinity;
    return Number(item.current_unit_price) - (sort === "gap" ? Number(item.target_unit_price) : 0);
  }

  items.sort(({ item: a }, { item: b }) => {
    const difference = sort === "price" || sort === "gap" ? sortValue(a) - sortValue(b) : 0;
    return difference || String(a.name).localeCompare(String(b.name));
  });
  return { ...paginate(items, params.get("page")), counts };
}

function runList(params: URLSearchParams): RunsData {
  const selected = runs.find(({ run }) => run.id === params.get("id"));
  return {
    runs: paginate(runs.map(({ run }) => run), params.get("page")),
    stats: { total: runs.length, successful: runs[0].run.successful, failed: runs[0].run.failed, suspicious: runs[0].run.suspicious },
    selectedId: selected?.run.id,
    results: selected && paginate(selected.results, params.get("resultsPage")),
  };
}

function saveItem(form: URLSearchParams) {
  const existingId = form.get("id");
  const product = existingId ? findProduct(existingId) : undefined;
  if (product?.item.archived_at) throw new Error("Restore the item before editing.");

  const name = form.get("name")?.trim();
  const currency = form.get("currency")?.trim().toUpperCase() ?? "";
  const quantity = Number(form.get("comparison_quantity"));
  const targetText = form.get("target_price")?.trim();
  const target = targetText ? Number(targetText) : null;
  if (!name || name.length > 500) throw new Error("Enter a product name.");
  if (!/^[A-Z]{3}$/.test(currency)) throw new Error("Enter a three-letter currency code.");
  if (!Number.isFinite(quantity) || quantity < 0.0001 || quantity > 10_000_000) {
    throw new Error("Quantity must be between 0.0001 and 10,000,000.");
  }
  if (target !== null && (!Number.isFinite(target) || target < 0 || target > 10_000_000_000)) {
    throw new Error("Enter a valid target price.");
  }

  const store = form.get("store")?.trim();
  const url = form.get("url")?.trim() || null;
  const note = form.get("note")?.trim() || null;
  if (!store && (url || note)) throw new Error("Enter a store name for this source.");
  if (url) {
    const address = URL.parse(url);
    if (!address || !["http:", "https:"].includes(address.protocol) || address.username || address.password || address.port) {
      throw new Error("Source URLs must use HTTP(S) without credentials or custom ports.");
    }
  }

  const id = existingId || `demo-${crypto.randomUUID()}`;
  const sources = product?.sources ?? [];
  const currentSource = sources.find((source) => !source.archived_at);
  if (store) {
    if (currentSource && currentSource.store === store && currentSource.url === url) {
      currentSource.note = note;
    } else {
      if (currentSource) currentSource.archived_at = new Date().toISOString();
      sources.push({ id: crypto.randomUUID(), store, url, note, archived_at: null });
    }
  }
  const item = {
    id, name, currency, comparison_quantity: quantity, unit: form.get("unit")?.trim() || null,
    target_price: target, target_unit_price: target === null ? null : target / quantity,
    tracking_enabled: Number(form.get("tracking_enabled") === "on"), archived_at: null,
  };
  products.set(id, { item, sources, history: product?.history ?? [] });
  return `/items/${id}`;
}

function mutate(operation: string, form: URLSearchParams): string {
  switch (operation) {
    case "save-item":
      return saveItem(form);
    case "archive-item":
    case "restore-item": {
      const { item } = findProduct(form.get("id") ?? "");
      item.archived_at = operation === "archive-item" ? new Date().toISOString() : null;
      item.tracking_enabled = 0;
      return "/";
    }
    case "exclude-price": {
      const id = form.get("item_id") ?? "";
      const { history } = findProduct(id);
      const price = history.find((row) => row.id === form.get("price_id"));
      if (!price || price.result_status !== "Suspicious" || price.excluded) {
        throw new Error("Active suspicious price not found.");
      }
      price.excluded = 1;
      price.excluded_at = new Date().toISOString();
      const { page } = paginate(history, form.get("page"));
      return `/items/${id}${page > 1 ? `?page=${page}` : ""}`;
    }
    default:
      throw new Error("This action requires the local app.");
  }
}

export function demoRequest(url: string, options?: RequestInit): unknown {
  const { pathname, searchParams } = new URL(url, "https://demo.invalid");
  const [, api, resource, id, action] = pathname.split("/");
  if (api !== "api") throw new Error("Unknown demo request.");

  if (pathname === "/api/scheduler" && (options?.method ?? "GET") === "GET") return getDemoSchedule();

  if (options?.method === "POST") {
    if (resource !== "mutations" || !(options.body instanceof URLSearchParams)) {
      throw new Error("This action requires the local app.");
    }
    return { redirect: mutate(id, options.body) };
  }

  switch (resource) {
    case "capabilities":
      return { scheduler: true };
    case "products":
      return productList(searchParams);
    case "items": {
      const product = findProduct(decodeURIComponent(id));
      return action === "history" ? paginate(product.history, searchParams.get("page")) : describeProduct(product);
    }
    case "runs":
      return runList(searchParams);
    case "notifications":
      return paginate(alerts, searchParams.get("page"));
    default:
      throw new Error("Unknown demo request.");
  }
}
