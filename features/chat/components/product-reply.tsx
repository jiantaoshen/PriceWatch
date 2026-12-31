import { Fragment } from "react";
import { Link } from "react-router";
import { money } from "@/lib/format";
import { isDemo } from "@/lib/mode";
import { buttonVariants } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import type { ProductAction } from "@/features/chat/types";

interface ProductReplyProps {
  action: ProductAction;
  content: string;
  current: boolean;
}

export function ProductReply({ action, content, current }: ProductReplyProps) {
  const { status, draft, operation, original, selection } = action;
  if (status === "results" && selection) {
    return (
      <div className="space-y-2 text-sm [overflow-wrap:anywhere]">
        <ul className="space-y-2">
          {selection.items.map((item) => {
            const address = item.url ? URL.parse(item.url) : null;
            const fields = [
              ["Store", item.store ?? "—"],
              ["URL", address && (address.protocol === "https:" || address.protocol === "http:") ? (
                <a className="underline" href={address.href} target="_blank" rel="noopener noreferrer">{item.url}</a>
              ) : item.url ?? "—"],
              ["Current price", money(item.currentPrice, item.currency)],
              ["Target price", money(item.targetPrice, item.currency)],
            ] as const;
            return (
              <li key={item.id}>
                <Card className="gap-2 rounded-xl p-3">
                  <strong>{item.name}{item.archivedAt && " · Archived"}</strong>
                  <dl className="grid grid-cols-[auto_minmax(0,1fr)] gap-x-4 gap-y-1">
                    {fields.map(([label, value]) => (
                      <Fragment key={label}>
                        <dt className="text-muted-foreground">{label}</dt>
                        <dd>{value}</dd>
                      </Fragment>
                    ))}
                  </dl>
                </Card>
              </li>
            );
          })}
        </ul>
        {current && selection.hasNext && <p>Reply <code>next</code> for more.</p>}
      </div>
    );
  }
  if (draft && (status === "preview" || status === "retry")) {
    const removing = operation === "delete";
    const heading = removing ? "Delete permanently?" : operation === "change" ? "Save changes?" : "Create product?";
    const confirmation = removing ? "Reply yes or ok to delete, or cancel."
      : operation === "change" ? "Reply yes or ok to save these changes, send another edit or reply cancel."
      : "Reply yes or ok to create this product. Reply cancel to discard it.";
    const currency = draft.currency === "SEK" ? "kr" : draft.currency;
    const fields = [
      ["Store", draft.store ?? "—"],
      ["URL", draft.url ?? "—"],
      ["Target price", draft.targetPrice == null ? `No target (${currency})` : `${draft.targetPrice} ${currency}`],
    ];

    return (
      <Card className="gap-3 rounded-xl p-3 text-sm [overflow-wrap:anywhere]">
        {action.notice && <p>{action.notice}</p>}
        {original && operation === "change" && (
          <p className="text-muted-foreground">Editing {original.name} · {original.store ?? "No store"}</p>
        )}
        <div className="flex flex-wrap items-center justify-between gap-2">
          <strong>{draft.name}{original?.archivedAt && " · Archived"}</strong>
          <span className="rounded-full border bg-background px-2.5 py-1 text-xs font-semibold">
            {!current && !isDemo ? "Previous preview" : status === "retry" ? "Save unconfirmed" : heading}
          </span>
        </div>
        <dl className="grid grid-cols-[auto_minmax(0,1fr)] gap-x-4 gap-y-1">
          {fields.map(([label, value]) => (
            <Fragment key={label}>
              <dt className="text-muted-foreground">{label}</dt>
              <dd>{value}</dd>
            </Fragment>
          ))}
        </dl>
        {removing && (
          <p className="font-medium text-destructive">
            This permanently removes the product, price history, scrape results and alerts. This cannot be undone.
          </p>
        )}
        {(current || isDemo) && (
          <p className="border-t pt-2 text-muted-foreground">
            {isDemo || status === "retry" ? content : confirmation}
          </p>
        )}
      </Card>
    );
  }

  return (
    <div className="space-y-2 text-sm leading-6 [overflow-wrap:anywhere]">
      <p className="whitespace-pre-wrap">{content}</p>
      {(status === "created" || status === "changed") && draft && (
        <Link className={buttonVariants({ variant: "brand", size: "sm" })} to={`/items/${encodeURIComponent(original?.id ?? draft.id)}`}>
          View product
        </Link>
      )}
    </div>
  );
}
