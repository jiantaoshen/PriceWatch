import { Fragment } from "react";
import { Link } from "react-router";
import { isDemo } from "@/lib/mode";
import { Badge } from "@/components/ui/badge";
import { buttonVariants } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import type { ProductAction } from "@/features/chat/types";

interface ProductReplyProps {
  action: ProductAction;
  content: string;
  current: boolean;
}

export function ProductReply({ action, content, current }: ProductReplyProps) {
  const { status, draft } = action;
  if (draft && (status === "preview" || status === "retry")) {
    const currency = draft.currency === "SEK" ? "kr" : draft.currency;
    const fields = [
      ["Store", draft.store],
      ["URL", draft.url],
      ["Target price", `${draft.targetPrice} ${currency}`],
      ["Quantity", `${draft.quantity} ${draft.quantity !== 1 && draft.unit === "item" ? "items" : draft.unit}`],
      ["Unit price", `${draft.unitPrice} ${currency}`],
      ["Tracking", "On"],
    ];

    return (
      <Card className="gap-3 rounded-xl p-3 text-sm [overflow-wrap:anywhere]">
        {action.notice && <p>{action.notice}</p>}
        <div className="flex flex-wrap items-center justify-between gap-2">
          <strong>{draft.name}</strong>
          <Badge variant="outline">
            {!current && !isDemo ? "Previous preview" : status === "retry" ? "Save unconfirmed" : "Create product?"}
          </Badge>
        </div>
        <dl className="grid grid-cols-[auto_minmax(0,1fr)] gap-x-4 gap-y-1">
          {fields.map(([label, value]) => (
            <Fragment key={label}>
              <dt className="text-muted-foreground">{label}</dt>
              <dd>{value}</dd>
            </Fragment>
          ))}
        </dl>
        {(current || isDemo) && (
          <p className="border-t pt-2 text-muted-foreground">
            {isDemo || status === "retry" ? content : "Reply yes, ok or 可以 to create this product. Reply cancel to discard it."}
          </p>
        )}
      </Card>
    );
  }

  return (
    <div className="space-y-2 text-sm leading-6 [overflow-wrap:anywhere]">
      <p className="whitespace-pre-wrap">{content}</p>
      {status === "created" && draft && (
        <Link className={buttonVariants({ variant: "brand", size: "sm" })} to={`/items/${encodeURIComponent(draft.id)}`}>
          View product
        </Link>
      )}
    </div>
  );
}
