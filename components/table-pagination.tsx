import { Link, useSearchParams } from "react-router-dom";
import type { PageInfo } from "../lib/contracts";
import { ui } from "../lib/ui";

type Props = { pagination: PageInfo; label: string; param?: string };

export function TablePagination({ pagination, label, param = "page" }: Props) {
  const [params] = useSearchParams();
  const { page, hasNext } = pagination;
  if (page === 1 && !hasNext) return null;

  function pageLink(target: number) {
    const next = new URLSearchParams(params);
    if (target === 1) next.delete(param);
    else next.set(param, String(target));
    return { search: next.toString() };
  }

  return (
    <nav aria-label={label} className="mt-4 flex flex-wrap items-center justify-end gap-3">
      {page > 1 && (
        <Link className={ui.secondaryButton} to={pageLink(page - 1)} rel="prev">
          Previous
        </Link>
      )}
      <span className={ui.small}>Page {page}</span>
      {hasNext && (
        <Link className={ui.secondaryButton} to={pageLink(page + 1)} rel="next">
          Next
        </Link>
      )}
    </nav>
  );
}
