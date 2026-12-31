import { Link, useSearchParams } from "react-router";
import type { PageInfo } from "@/lib/contracts";
import {
  Pagination,
  PaginationContent,
  PaginationItem,
  PaginationLink,
  PaginationNext,
  PaginationPrevious,
} from "@/components/ui/pagination";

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
    <Pagination aria-label={label} className="mt-4">
      <PaginationContent>
        {page > 1 && (
          <PaginationItem>
            <PaginationPrevious render={<Link to={pageLink(page - 1)} />} rel="prev" />
          </PaginationItem>
        )}
        <PaginationItem>
          <PaginationLink isActive aria-label={`Page ${page}`} render={<Link to={pageLink(page)} />}>
            {page}
          </PaginationLink>
        </PaginationItem>
        {hasNext && (
          <PaginationItem>
            <PaginationNext render={<Link to={pageLink(page + 1)} />} rel="next" />
          </PaginationItem>
        )}
      </PaginationContent>
    </Pagination>
  );
}
