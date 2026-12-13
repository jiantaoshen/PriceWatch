/** Item/source mutations use explicit SQLite transactions and preserve IDs. */
import { randomUUID } from "node:crypto";
import type { DatabaseSync } from "node:sqlite";
import { refreshBest } from "./best-price.ts";
import { all, transaction, withDb } from "./db.ts";

export function required(
  value: FormDataEntryValue | null,
  max = 500,
): string {
  const result = String(value ?? "").trim();
  if (!result || result.length > max) {
    throw new Error("Required text is empty or too long.");
  }
  return result;
}

export function positive(
  value: FormDataEntryValue | null,
  fallback: number,
): number {
  const number = Number(value ?? fallback);

  if (
    !Number.isFinite(number) ||
    number < 0.0001 ||
    number > 10_000_000 ||
    Number(number.toFixed(4)) === 0
  ) {
    throw new Error("Quantity must be between 0.0001 and 10,000,000.");
  }

  return Number(number.toFixed(4));
}

export function optionalPrice(
  value: FormDataEntryValue | null,
): string | null {
  if (value === null || String(value).trim() === "") return null;

  const number = Number(value);
  if (!Number.isFinite(number) || number < 0 || number > 1e10) {
    throw new Error("Invalid price.");
  }

  return number.toFixed(4);
}

export function saveItem(form: FormData, itemId?: string, currentSourceId?: number | null) {
  const id = itemId || randomUUID();
  const name = required(form.get("name"));
  const currency = required(form.get("currency"), 3).toUpperCase();

  if (!/^[A-Z]{3}$/.test(currency)) {
    throw new Error("Currency must be a three-letter code.");
  }

  const unit = String(form.get("unit") || "").trim() || null;
  if (unit && unit.length > 80) {
    throw new Error("Unit is too long.");
  }

  const quantity = positive(form.get("comparison_quantity"), 1);
  const target = optionalPrice(form.get("target_price"));
  const targetUnit =
    target === null ? null : (Number(target) / quantity).toFixed(6);
  const enabled = form.get("tracking_enabled") === "on" ? 1 : 0;
  const now = new Date().toISOString();

  withDb((db) =>
    transaction(db, () => {
      if (itemId) {
        const result = db.prepare(
          `UPDATE tracked_items SET name=?,currency=?,unit=?,
            target_price=?,comparison_quantity=?,target_unit_price=?,tracking_enabled=?,updated_at=?
            WHERE id=? AND archived_at IS NULL`,
        ).run(
          name,
          currency,
          unit,
          target,
          quantity.toFixed(4),
          targetUnit,
          enabled,
          now,
          id,
        );

        if (!result.changes) throw new Error("Item not found.");
        if (currentSourceId !== undefined) {
          saveSourceSettings(db, id, currentSourceId, form, now);
        }
      } else {
        db.prepare(
          `INSERT INTO tracked_items
            (id,item_type,name,currency,unit,target_price,comparison_quantity,target_unit_price,
             tracking_enabled,created_at,updated_at)
            VALUES (?,?,?,?,?,?,?,?,?,?,?)`,
        ).run(
          id,
          "Product",
          name,
          currency,
          unit,
          target,
          quantity.toFixed(4),
          targetUnit,
          enabled,
          now,
          now,
        );
      }
    }),
  );

  return id;
}

export function archiveItem(id: string) {
  withDb((db) =>
    transaction(db, () => {
      db.prepare(
        "UPDATE tracked_items SET tracking_enabled=0,archived_at=?,updated_at=? WHERE id=?",
      ).run(new Date().toISOString(), new Date().toISOString(), id);
    }),
  );
}

function archiveSourceRow(db: DatabaseSync, id: number, itemId: string, now: string) {
  db.prepare(
    "UPDATE item_sources SET archived_at=?,scraping_enabled=0,updated_at=? WHERE id=? AND item_id=?",
  ).run(now, now, id, itemId);
}

/** Check the source seen by the user under the same write lock as the save. */
function getCurrentSource(db: DatabaseSync, itemId: string, expectedId: number | null) {
  const sources = all(
    db,
    "SELECT id,store,url FROM item_sources WHERE item_id=? AND archived_at IS NULL LIMIT 2",
    itemId,
  );
  if (sources.length > 1) {
    throw new Error("Archive the extra sources before changing the current source.");
  }
  const [current] = sources;
  const currentId = current ? Number(current.id) : null;
  if (currentId !== expectedId) {
    throw new Error("The current source changed. Refresh this page and try again.");
  }
  return current;
}

function readSourceFields(form: FormData) {
  const store = required(form.get("store"), 200);
  const rawUrl = String(form.get("url") || "").trim();

  if (rawUrl) {
    if (rawUrl.length > 2048 || /[\u0000-\u001f\u007f]/.test(rawUrl)) {
      throw new Error("Invalid source URL.");
    }

    let parsed: URL;
    try {
      parsed = new URL(rawUrl);
    } catch {
      throw new Error("Invalid source URL.");
    }

    if (
      !["http:", "https:"].includes(parsed.protocol) ||
      !parsed.hostname ||
      parsed.username ||
      parsed.password ||
      (parsed.port &&
        parsed.port !== (parsed.protocol === "https:" ? "443" : "80"))
    ) {
      throw new Error(
        "Source URLs must use public HTTP(S) without credentials or custom ports.",
      );
    }
  }

  const quantity = positive(form.get("default_quantity") || null, 1).toFixed(4);
  const enabled = rawUrl && form.get("scraping_enabled") === "on" ? 1 : 0;
  const note = String(form.get("note") || "").trim() || null;
  if (note && note.length > 2000) {
    throw new Error("Source note is too long.");
  }
  return { store, url: rawUrl || null, enabled, quantity, note };
}

function insertSource(
  db: DatabaseSync,
  itemId: string,
  source: ReturnType<typeof readSourceFields>,
  currentSourceId: number | null,
  now: string,
) {
  if (currentSourceId !== null) archiveSourceRow(db, currentSourceId, itemId, now);
  db.prepare(
    "INSERT INTO item_sources (item_id,store,url,scraping_enabled,default_quantity,note,created_at,updated_at) VALUES (?,?,?,?,?,?,?,?)",
  ).run(itemId, source.store, source.url, source.enabled, source.quantity, source.note, now, now);
  if (currentSourceId !== null) refreshBest(db, itemId, now, "SourceChange");
}

function saveSourceSettings(
  db: DatabaseSync,
  itemId: string,
  currentSourceId: number | null,
  form: FormData,
  now: string,
) {
  const current = getCurrentSource(db, itemId, currentSourceId);
  if (!current && !["store", "url", "default_quantity", "note", "scraping_enabled"]
    .some((field) => String(form.get(field) ?? "").trim())) {
    return;
  }

  const source = readSourceFields(form);
  // Keep the original store and URL attached to its historical prices.
  if (current && String(current.store).trim() === source.store &&
      (String(current.url ?? "").trim() || null) === source.url) {
    db.prepare(
      "UPDATE item_sources SET scraping_enabled=?,default_quantity=?,note=?,updated_at=? WHERE id=? AND item_id=?",
    ).run(source.enabled, source.quantity, source.note, now, currentSourceId, itemId);
  } else {
    insertSource(db, itemId, source, currentSourceId, now);
  }
}

export function addSource(form: FormData, currentSourceId: number | null = null) {
  const itemId = required(form.get("item_id"), 40);
  const source = readSourceFields(form);

  const now = new Date().toISOString();
  withDb((db) =>
    transaction(db, () => {
      getCurrentSource(db, itemId, currentSourceId);
      insertSource(db, itemId, source, currentSourceId, now);
    }),
  );

  return itemId;
}

export function archiveSource(id: number, itemId: string) {
  withDb((db) =>
    transaction(db, () => {
      const now = new Date().toISOString();
      archiveSourceRow(db, id, itemId, now);
      refreshBest(db, itemId, now, "SourceChange");
    }),
  );
}

/** Restore an archived item without re-enabling its scraping automatically. */
export function restoreItem(id: string) {
  withDb((db) =>
    transaction(db, () => {
      const now = new Date().toISOString();
      db.prepare(
        "UPDATE tracked_items SET archived_at=NULL,tracking_enabled=0,updated_at=? WHERE id=?",
      ).run(now, id);
    }),
  );
}

/** Restore a source without silently re-enabling automatic network requests. */
export function restoreSource(id: number, itemId: string, currentSourceId: number | null = null) {
  if (!Number.isSafeInteger(id) || id <= 0 || !itemId) {
    throw new Error("Invalid source.");
  }
  if (id === currentSourceId) throw new Error("Archived source not found.");

  withDb((db) =>
    transaction(db, () => {
      const now = new Date().toISOString();
      getCurrentSource(db, itemId, currentSourceId);
      if (currentSourceId !== null) archiveSourceRow(db, currentSourceId, itemId, now);
      const result = db.prepare(
        `UPDATE item_sources
          SET archived_at=NULL,scraping_enabled=0,updated_at=?
          WHERE id=? AND item_id=? AND archived_at IS NOT NULL`,
      ).run(now, id, itemId);

      if (!result.changes) {
        throw new Error("Archived source not found.");
      }

      refreshBest(db, itemId, now, "SourceChange");
    }),
  );
}

/** Explicitly choose whether an active source may be automatically scraped. */
export function setSourceScraping(id: number, itemId: string, enabled: boolean) {
  if (!Number.isSafeInteger(id) || id <= 0 || !itemId) {
    throw new Error("Invalid source.");
  }

  withDb((db) =>
    transaction(db, () => {
      const now = new Date().toISOString();
      const result = db.prepare(
        `UPDATE item_sources SET scraping_enabled=?,updated_at=?
         WHERE id=? AND item_id=? AND archived_at IS NULL
           AND (?=0 OR (url IS NOT NULL AND TRIM(url)!=''))`,
      ).run(enabled ? 1 : 0, now, id, itemId, enabled ? 1 : 0);

      if (!result.changes) {
        throw new Error("Active source not found or has no URL.");
      }
    }),
  );
}
