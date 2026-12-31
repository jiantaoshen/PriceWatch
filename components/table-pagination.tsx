import { ChevronLeftIcon, ChevronRightIcon } from "lucide-react";
import { Link, useSearchParams } from "react-router";
import type { PageInfo } from "@/lib/contracts";

type Props = { pagination: PageInfo; label: string; param?: string; resetParams?: string[] };

export function TablePagination({ pagination, label, param = "page", resetParams = [] }: Props) {
  const [params] = useSearchParams();
  const { page, hasNext } = pagination;
  if (page === 1 && !hasNext) return null;

  function pageLink(target: number) {
    const next = new URLSearchParams(params);
    for (const key of resetParams) next.delete(key);
    if (target === 1) next.delete(param);
    else next.set(param, String(target));
    return { search: next.toString() };
  }

  return (
    <nav aria-label={label} className="mt-4">
      <ul className="flex justify-center gap-0.5 text-sm font-semibold">
        {page > 1 && (
          <li>
            <Link
              to={pageLink(page - 1)}
              rel="prev"
              aria-label="Go to previous page"
              className="flex h-9 items-center gap-2 rounded-xl pr-4 pl-1.5 hover:bg-accent focus-visible:outline-brand"
            >
              <ChevronLeftIcon aria-hidden="true" />
              <span className="hidden sm:block">Previous</span>
            </Link>
          </li>
        )}
        <li>
          <Link
            to={pageLink(page)}
            aria-current="page"
            aria-label={`Page ${page}`}
            className="grid size-9 place-items-center rounded-xl border bg-background shadow-sm hover:bg-accent focus-visible:outline-brand"
          >
            {page}
          </Link>
        </li>
        {hasNext && (
          <li>
            <Link
              to={pageLink(page + 1)}
              rel="next"
              aria-label="Go to next page"
              className="flex h-9 items-center gap-2 rounded-xl pr-1.5 pl-4 hover:bg-accent focus-visible:outline-brand"
            >
              <span className="hidden sm:block">Next</span>
              <ChevronRightIcon aria-hidden="true" />
            </Link>
          </li>
        )}
      </ul>
    </nav>
  );
}
