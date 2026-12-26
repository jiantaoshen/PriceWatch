export type PageInfo = { page: number; hasNext: boolean };
export type Page<T> = PageInfo & { items: T[] };
export type Capabilities = { scheduler: boolean };

// SQLite returns decimal text. Demo fixtures use numeric values.
export type DecimalValue = string | number;
export type RecordId = string | number;
export type ScrapeStatus = "Success" | "Failed";
