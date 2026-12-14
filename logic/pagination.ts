import type { DatabaseSync } from "node:sqlite";
import type { Page, Row } from "../lib/contracts.ts";
import { all, type Value } from "./db.ts";

const pageSize = 10;

export function readPage(requestedPage: string | null): number {
  const requested = Number(requestedPage);
  const offset = (requested - 1) * pageSize;
  return Number.isSafeInteger(requested) && requested >= 1 && Number.isSafeInteger(offset) ? requested : 1;
}

export function queryPage(db: DatabaseSync, requestedPage: string | null, sql: string, ...params: Value[]): Page<Row> {
  const page = readPage(requestedPage);
  const rows = all(db, `${sql} LIMIT ? OFFSET ?`, ...params, pageSize + 1, (page - 1) * pageSize);

  return { page, hasNext: rows.length > pageSize, items: rows.slice(0, pageSize) };
}
