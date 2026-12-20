import type { SubmitEvent } from "react";
import { Link, useNavigate } from "react-router";
import type { ProductListData } from "@/features/products/types";
import { money, text } from "@/lib/format";
import { cn } from "@/lib/utils";
import { TablePagination } from "@/components/table-pagination";
import { Button } from "@/components/ui/button";
import { EmptyState } from "@/components/ui/feedback";
import { Input, Select } from "@/components/ui/input";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { MutedText } from "@/components/ui/typography";

type ProductListProps = { filter: string; search: string; sort: string; data: ProductListData };

export function ProductList({ filter, search, sort, data }: ProductListProps) {
  const navigate = useNavigate();
  const { counts, items: visible } = data;
  const filters = [
    { id: "active", label: "Active", count: counts.active },
    { id: "below", label: "Below target", count: counts.below },
    { id: "drops", label: "Price drops", count: counts.drops },
    { id: "increases", label: "Price increases", count: counts.increases },
    { id: "archived", label: "Archived", count: counts.archived },
  ];

  function applyFilters(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const query = new URLSearchParams({ filter, q: text(form.get("q")), sort: text(form.get("sort")) });
    void navigate({ pathname: "/product", search: query.toString() });
  }

  return (
    <>
      <nav aria-label="Item filters" className="mb-5 flex flex-wrap gap-2">
        {filters.map(({ id, label, count }) => (
          <Link
            key={id}
            to={`/product?filter=${id}`}
            className={cn(
              "rounded-lg border border-line px-3 py-2 text-[13px] font-semibold no-underline",
              filter === id
                ? "bg-[#edf3f9] text-ink"
                : "bg-white text-muted-foreground hover:bg-soft hover:text-ink",
            )}
          >
            {label} · {count}
          </Link>
        ))}
      </nav>

      <div className="mb-4 flex flex-wrap items-center gap-3">
        <form
          action="/product"
          method="get"
          onSubmit={applyFilters}
          className="flex min-w-0 flex-1 flex-wrap gap-2 sm:flex-nowrap"
        >
          <input type="hidden" name="filter" value={filter} />
          <Input
            name="q"
            defaultValue={search}
            placeholder="Search products or stores…"
            aria-label="Search items"
            className="min-w-0 sm:max-w-105"
          />
          <Select
            name="sort"
            defaultValue={sort}
            aria-label="Sort items"
            className="w-auto min-w-40"
          >
            <option value="name">Name</option>
            <option value="price">Current price</option>
            <option value="gap">Target gap</option>
          </Select>
          <Button type="submit" variant="secondary-outline" size="compact">
            Apply
          </Button>
        </form>
      </div>

      {visible.length > 0 ? (
        <div className="overflow-hidden rounded-xl border border-line bg-card">
          <Table aria-label="Products">
            <TableHeader className="bg-muted/50">
              <TableRow>
                <TableHead scope="col" className="px-4">Product</TableHead>
                <TableHead scope="col">Store</TableHead>
                <TableHead scope="col" className="text-right">Current unit price</TableHead>
                <TableHead scope="col" className="text-right">Target</TableHead>
                <TableHead scope="col" className="text-right">Previous</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {visible.map(({ item, belowTarget, changePercent }) => {
                const id = text(item.id);
                const currency = text(item.currency) || "SEK";
                const sourceCount = Number(item.sources ?? 0);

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
                      {item.current_stores || (
                        <span className="text-muted-foreground">
                          {sourceCount} {sourceCount === 1 ? "store" : "stores"}
                        </span>
                      )}
                    </TableCell>
                    <TableCell className={cn("text-right font-semibold tabular-nums", belowTarget && "text-price-good")}>
                      {money(item.current_unit_price, currency)}
                    </TableCell>
                    <TableCell className="text-right tabular-nums">
                      {money(item.target_unit_price, currency)}
                    </TableCell>
                    <TableCell className="text-right tabular-nums">
                      {money(item.previous_unit_price, currency)}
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
