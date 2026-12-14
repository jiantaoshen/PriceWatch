/** Parameterized read-only queries against the existing SQLite tables. */
import type { RunsData } from "../lib/contracts.ts";
import { all, one, withDb } from "./db.ts";
import { queryPage } from "./pagination.ts";

export function itemDetails(id: string) {
  return withDb((db) => ({
    item: one(db, "SELECT * FROM tracked_items WHERE id=?", id),
    sources: all(
      db,
      `SELECT s.*, (SELECT p.price FROM price_history p
          LEFT JOIN scrape_results r ON r.id=p.scrape_result_id
          WHERE p.source_id=s.id AND COALESCE(r.review_status,'')!='Rejected'
          ORDER BY p.recorded_at DESC,p.id DESC LIMIT 1) AS last_price,
          (SELECT p.recorded_at FROM price_history p
          LEFT JOIN scrape_results r ON r.id=p.scrape_result_id
          WHERE p.source_id=s.id AND COALESCE(r.review_status,'')!='Rejected'
          ORDER BY p.recorded_at DESC,p.id DESC LIMIT 1) AS price_at
        FROM item_sources s
        WHERE s.item_id=? AND s.archived_at IS NULL
        ORDER BY s.store`,
      id,
    ),
    archivedSources: all(
      db,
      `SELECT id,store,url,archived_at,scraping_enabled
       FROM item_sources
       WHERE item_id=? AND archived_at IS NOT NULL
       ORDER BY archived_at DESC,id DESC`,
      id,
    ),
    bestHistory: all(
      db,
      `SELECT b.unit_price,b.recorded_at FROM best_price_states b
       WHERE b.item_id=? AND EXISTS (
         SELECT 1 FROM best_price_state_sources bs
         JOIN price_history h ON h.id=(
           SELECT h2.id FROM price_history h2
           LEFT JOIN scrape_results r2 ON r2.id=h2.scrape_result_id
           WHERE h2.source_id=bs.source_id
             AND h2.recorded_at<=b.recorded_at
             AND COALESCE(r2.review_status,'')!='Rejected'
           ORDER BY h2.recorded_at DESC,h2.id DESC LIMIT 1
         )
         WHERE bs.best_price_state_id=b.id
           AND ABS(CAST(h.unit_price AS REAL)-CAST(b.unit_price AS REAL))<0.000001
       )
       ORDER BY b.recorded_at DESC,b.id DESC LIMIT 80`,
      id,
    ).reverse(),
  }));
}

export function itemHistory(id: string, page: string | null) {
  return withDb((db) => {
    if (!one(db, "SELECT id FROM tracked_items WHERE id=?", id)) return undefined;
    return queryPage(
      db,
      page,
      `SELECT p.id,p.price,p.quantity,p.unit_price,p.origin,p.recorded_at,s.store,
          r.result_status,r.suspicious_reason,
          CASE WHEN r.review_status='Rejected' THEN 1 ELSE 0 END AS excluded,
          r.reviewed_at AS excluded_at
        FROM price_history p JOIN item_sources s ON s.id=p.source_id
        LEFT JOIN scrape_results r ON r.id=p.scrape_result_id
        WHERE p.item_id=? ORDER BY p.recorded_at DESC,p.id DESC`,
      id,
    );
  });
}

export function runOverview(id: string | null, page: string | null, resultsPage: string | null): RunsData {
  return withDb((db) => {
    const runs = queryPage(
      db,
      page,
      `SELECT id,started_at,finished_at,status,total_items,successful,failed,suspicious
        FROM scrape_runs ORDER BY started_at DESC,id DESC`,
    );
    const summary = one(
      db,
      `SELECT (SELECT COUNT(*) FROM scrape_runs) AS total,successful,failed,suspicious
        FROM scrape_runs ORDER BY started_at DESC,id DESC LIMIT 1`,
    );
    const selectedId = id && one(db, "SELECT id FROM scrape_runs WHERE id=?", id) ? id : undefined;
    const results = selectedId
      ? queryPage(
          db,
          resultsPage,
          `SELECT r.id,r.result_status,r.scraped_price,r.error,r.suspicious_reason,
              r.observed_at,i.name,s.store
            FROM scrape_results r JOIN tracked_items i ON i.id=r.item_id
            LEFT JOIN item_sources s ON s.id=r.source_id
            WHERE r.run_id=? ORDER BY i.name,r.id`,
          selectedId,
        )
      : undefined;
    return {
      runs,
      selectedId,
      results,
      stats: {
        total: Number(summary?.total ?? 0),
        successful: Number(summary?.successful ?? 0),
        failed: Number(summary?.failed ?? 0),
        suspicious: Number(summary?.suspicious ?? 0),
      },
    };
  });
}
