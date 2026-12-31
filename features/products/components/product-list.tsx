import type { SubmitEvent } from "react";
import { Link, useSearchParams } from "react-router";
import type { ProductListData } from "@/features/products/types";
import { money, text } from "@/lib/format";
import { TablePagination } from "@/components/table-pagination";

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
      <button type="submit" className="cursor-pointer rounded-lg border border-line bg-white px-4 py-2.5 text-[13px] font-semibold text-ink hover:bg-soft focus-visible:outline-brand">
        Apply
      </button>
    </form>
  );
}

export function ProductList({ data }: { data: ProductListData }) {
  const { items: visible } = data;

  return (
    <>
      {visible.length > 0 ? (
        <div className="overflow-x-auto rounded-xl border border-line bg-card">
          <table aria-label="Products" className="w-full text-sm whitespace-nowrap">
            <thead>
              <tr className="h-10 border-b bg-muted/50 *:font-medium">
                <th scope="col" className="px-4 text-left">Product</th>
                <th scope="col" className="px-2 text-left">Store</th>
                <th scope="col" className="px-2 text-right">Current price</th>
                <th scope="col" className="px-2 text-right">Target</th>
                <th scope="col" className="px-2 text-right">Previous</th>
              </tr>
            </thead>
            <tbody className="divide-y">
              {visible.map(({ item, belowTarget, changePercent }) => {
                const id = text(item.id);
                const currency = text(item.currency) || "SEK";

                return (
                  <tr key={id} className="hover:bg-muted/50">
                    <td className="min-w-48 max-w-sm px-4 py-3 whitespace-normal">
                      <Link
                        to={`/items/${encodeURIComponent(id)}`}
                        className="font-semibold wrap-anywhere text-brand hover:underline"
                      >
                        {text(item.name)}
                      </Link>
                    </td>
                    <td className="max-w-56 p-2 whitespace-normal wrap-anywhere">
                      {item.store ?? <span className="text-muted-foreground">&mdash;</span>}
                    </td>
                    <td className={`p-2 text-right font-semibold tabular-nums${belowTarget ? " text-price-good" : ""}`}>
                      {money(item.current_price, currency)}
                    </td>
                    <td className="p-2 text-right tabular-nums">
                      {money(item.target_price, currency)}
                    </td>
                    <td className="p-2 text-right tabular-nums">
                      {money(item.previous_price, currency)}
                      {changePercent !== null && <p className="text-xs/5 text-muted-foreground">{changePercent}%</p>}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      ) : (
        <p className="rounded-xl border border-dashed border-line px-6 py-10 text-center text-sm text-muted-foreground">
          No matching products. Add a product or change the filter.
        </p>
      )}
      <TablePagination pagination={data} label="Products pagination" />
    </>
  );
}
