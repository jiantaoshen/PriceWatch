import { cn } from "@/lib/utils";
import type { ComponentProps, ReactNode } from "react";

export function PageHeading({
  title,
  description,
  eyebrow,
  action,
}: {
  title: ReactNode;
  description?: ReactNode;
  eyebrow?: string;
  action?: ReactNode;
}) {
  return (
    <header className={cn("mb-6", action && "flex flex-col items-start justify-between gap-4 md:flex-row md:items-end")}>
      <div>
        {eyebrow && <p className="mb-2 text-[11px] font-bold uppercase tracking-widest text-brand">{eyebrow}</p>}
        <h1 className="mb-2 text-3xl font-semibold tracking-tight text-ink">{title}</h1>
        {description && <MutedText className="max-w-3xl leading-6">{description}</MutedText>}
      </div>
      {action}
    </header>
  );
}

export function SectionTitle({ className, ...props }: ComponentProps<"h2">) {
  return <h2 className={cn("mb-4 text-lg font-semibold text-ink", className)} {...props} />;
}

export function MutedText({ className, size = "sm", ...props }: ComponentProps<"p"> & { size?: "sm" | "xs" }) {
  return <p className={cn("text-muted-foreground", size === "xs" ? "text-xs leading-5" : "text-sm", className)} {...props} />;
}
