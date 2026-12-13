import { excludeSuspiciousPrice } from "./price-exclusions.ts";
import {
  addSource, archiveItem, archiveSource, required, restoreItem, restoreSource, saveItem, setSourceScraping,
} from "./write-items.ts";
import { addManualPrice } from "./write-prices.ts";

export function updatePrices(operation: string, form: FormData): string | undefined {
  const detail = (id: string) => `/items/${encodeURIComponent(id)}`;
  switch (operation) {
    case "save-item":
      return detail(saveItem(form, String(form.get("id") || "") || undefined));
    case "archive-item":
      archiveItem(required(form.get("id")));
      return "/";
    case "restore-item":
      restoreItem(required(form.get("id")));
      return "/";
    case "add-source":
      return detail(addSource(form));
    case "add-price":
      return detail(addManualPrice(form));
    case "archive-source":
    case "restore-source":
    case "set-source-scraping":
    case "exclude-price": {
      const id = required(form.get("item_id"));
      if (operation === "exclude-price") {
        excludeSuspiciousPrice(id, Number(form.get("price_id")));
      } else {
        const source = Number(form.get("source_id"));
        if (operation === "archive-source") archiveSource(source, id);
        else if (operation === "restore-source") restoreSource(source, id);
        else setSourceScraping(source, id, form.get("enabled") === "1");
      }
      return detail(id);
    }
  }
}
