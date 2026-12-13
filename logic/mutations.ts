import { excludeSuspiciousPrice } from "./price-exclusions.ts";
import { readPage } from "./pagination.ts";
import {
  addSource, archiveItem, archiveSource, required, restoreItem, restoreSource, saveItem,
} from "./write-items.ts";
import { addManualPrice } from "./write-prices.ts";

function currentSourceId(form: FormData): number {
  const value = form.get("current_source_id");
  const id = Number(value);
  if (typeof value !== "string" || !/^\d+$/.test(value) || !Number.isSafeInteger(id) || id <= 0) {
    throw new Error("Invalid current source. Refresh this page and try again.");
  }
  return id;
}

export function updatePrices(operation: string, form: FormData): string | undefined {
  const detail = (id: string) => `/items/${encodeURIComponent(id)}`;
  switch (operation) {
    case "save-item": {
      const id = String(form.get("id") || "") || undefined;
      if (!form.has("current_source_id")) return detail(saveItem(form, id));
      const sourceId = form.get("current_source_id") === "" ? null : currentSourceId(form);
      return detail(saveItem(form, id, sourceId));
    }
    case "archive-item":
      archiveItem(required(form.get("id")));
      return "/";
    case "restore-item":
      restoreItem(required(form.get("id")));
      return "/";
    case "add-source":
      return detail(addSource(form));
    case "replace-source":
      return detail(addSource(form, currentSourceId(form)));
    case "add-price":
      return detail(addManualPrice(form));
    case "archive-source":
    case "restore-source": {
      const id = required(form.get("item_id"));
      const source = Number(form.get("source_id"));
      if (operation === "archive-source") archiveSource(source, id);
      else {
        restoreSource(source, id, form.has("current_source_id") ? currentSourceId(form) : null);
      }
      return detail(id);
    }
    case "exclude-price": {
      const id = required(form.get("item_id"));
      excludeSuspiciousPrice(id, Number(form.get("price_id")));
      const page = readPage(String(form.get("page") ?? ""));
      return page > 1 ? `${detail(id)}?page=${page}` : detail(id);
    }
  }
}
