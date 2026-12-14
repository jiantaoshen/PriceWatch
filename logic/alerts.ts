/** Read the existing price-alert ledger (no schema change). */
import { withDb } from "./db.ts";
import { queryPage } from "./pagination.ts";

export function recentAlerts(page: string | null) {
  return withDb((db) =>
    queryPage(
      db,
      page,
      `SELECT e.id,e.unit_price,e.target_unit_price,
          e.status,e.error,e.created_at,e.sent_at,i.name,i.currency
        FROM price_alert_events e
        LEFT JOIN tracked_items i ON i.id=e.item_id
        ORDER BY e.created_at DESC,e.id DESC`,
    ),
  );
}
