import type { SubmitEvent } from "react";
import { Link, useSearchParams } from "react-router";
import type { ProductListData } from "@/features/products/types";
import { money, text } from "@/lib/format";
import { cn } from "@/lib/utils";
import { TablePagination } from "@/components/table-pagination";
import { Button } from "@/components/ui/button";
import { EmptyState } from "@/components/ui/feedback";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { MutedText } from "@/components/ui/typography";

export function ProductFilters() {
  const [params, setParams] = useSearchParams();
  const search = params.get("q") ?? "";
  const sort = params.get("sort") ?? "name";

  function applyFilters(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    const query = new URLSearchParams();
    for (const [name, value] of new FormData(event.currentTarget)) {
      if (typeof value === "string" && value) query.append(name, value);
    }
    setParams(query);
  }

  return (
    <form
      role="search"
      aria-label="Product filters"
      onSubmit={applyFilters}
      className="mb-4 grid grid-cols-[minmax(0,1fr)_auto] items-center gap-2 sm:grid-cols-[auto_minmax(0,1fr)_auto] lg:grid-cols-[minmax(0,1fr)_auto_10rem_auto]"
    >
      <input
        key={`search-${search}`}
        className="col-span-full min-w-0 rounded-lg border bg-white px-3 py-2.5 text-sm focus:outline-2 focus:outline-brand lg:col-span-1"
        name="q"
        defaultValue={search}
        placeholder="Search products or stores…"
        aria-label="Search items"
      />
      <div className="col-span-full flex flex-wrap items-center gap-x-5 sm:col-span-1 sm:px-2">
        {Object.entries({ below: "Below target", archived: "Archived" }).map(([value, label]) => (
          <label key={value} className="inline-flex min-h-10 cursor-pointer items-center gap-2 text-sm font-medium">
            <input
              className="size-4 accent-brand"
              type="checkbox"
              name="filter"
              value={value}
              checked={params.has("filter", value)}
              onChange={(event) => event.currentTarget.form?.requestSubmit()}
            />
            {label}
          </label>
        ))}
      </div>
      <select
        key={`sort-${sort}`}
        className="rounded-lg border bg-white px-3 py-2.5 text-sm focus:outline-2 focus:outline-brand"
        name="sort"
        defaultValue={sort}
        aria-label="Sort items"
      >
        <option value="name">Name</option>
        <option value="price">Current price</option>
        <option value="gap">Target gap</option>
      </select>
      <Button type="submit" variant="secondary-outline" size="compact">
        Apply
      </Button>
    </form>
  );
}

export function ProductList({ data }: { data: ProductListData }) {
  const { items: visible } = data;

  return (
    <>
      {visible.length > 0 ? (
        <div className="overflow-hidden rounded-xl border border-line bg-card">
          <Table aria-label="Products">
            <TableHeader className="bg-muted/50">
              <TableRow>
                <TableHead scope="col" className="px-4">Product</TableHead>
                <TableHead scope="col">Store</TableHead>
                <TableHead scope="col" className="text-right">Current price</TableHead>
                <TableHead scope="col" className="text-right">Target</TableHead>
                <TableHead scope="col" className="text-right">Previous</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {visible.map(({ item, belowTarget, changePercent }) => {
                const id = text(item.id);
                const currency = text(item.currency) || "SEK";

                return (
                  <TableRow key={id}>
                    <TableCell className="min-w-48 max-w-sm px-4 py-3 whitespace-normal">
                      <Link
                        to={`/items/${encodeURIComponent(id)}`}
                        className="font-semibold wrap-anywhere text-brand hover:underline"
                      >
                        {text(item.name)}
                      </Link>
                    </TableCell>
                    <TableCell className="max-w-56 whitespace-normal wrap-anywhere">
                      {item.store ?? <span className="text-muted-foreground">&mdash;</span>}
                    </TableCell>
                    <TableCell className={cn("text-right font-semibold tabular-nums", belowTarget && "text-price-good")}>
                      {money(item.current_price, currency)}
                    </TableCell>
                    <TableCell className="text-right tabular-nums">
                      {money(item.target_price, currency)}
                    </TableCell>
                    <TableCell className="text-right tabular-nums">
                      {money(item.previous_price, currency)}
                      {changePercent !== null && <MutedText size="xs">{changePercent}%</MutedText>}
                    </TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
        </div>
      ) : (
        <EmptyState>
          No matching products. Add a product or change the filter.
        </EmptyState>
      )}
      <TablePagination pagination={data} label="Products pagination" />
    </>
  );
}
