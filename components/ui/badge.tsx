// This file provides the shadcn/ui Badge primitive and owns reusable badge shape, colors, spacing, and variants.
import { mergeProps } from "@base-ui/react/merge-props";
import { useRender } from "@base-ui/react/use-render";
import { cva, type VariantProps } from "class-variance-authority";
import { cn } from "@/lib/utils";
import type { ComponentProps } from "react";

const badgeVariants = cva(
  "inline-flex w-fit shrink-0 items-center justify-center overflow-hidden whitespace-nowrap rounded-full border border-transparent px-2.5 py-1 text-xs font-semibold focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 aria-invalid:border-destructive aria-invalid:ring-destructive/20 [&>svg]:pointer-events-none [&>svg]:shrink-0",
  {
    variants: {
      variant: {
        default: "bg-primary text-primary-foreground",
        secondary: "bg-secondary text-secondary-foreground",
        destructive: "bg-destructive text-destructive-foreground",
        outline: "border-border bg-background text-foreground",
        ghost: "bg-transparent text-foreground",
        link: "bg-transparent text-primary underline-offset-4 hover:underline",
      },
    },
    defaultVariants: {
      variant: "default",
    },
  },
);

function Badge({
  className,
  variant = "default",
  render,
  ...props
}: useRender.ComponentProps<"span"> & VariantProps<typeof badgeVariants>) {
  return useRender({
    defaultTagName: "span",
    props: mergeProps<"span">(
      {
        className: cn(badgeVariants({ variant }), className),
      },
      props,
    ),
    render,
    state: {
      slot: "badge",
      variant,
    },
  });
}

const statusTones = {
  neutral: "bg-slate-100 text-muted-foreground",
  success: "bg-green-50 text-green-800",
  warning: "bg-amber-50 text-amber-800",
  error: "bg-red-50 text-red-800",
};

function StatusBadge({
  tone = "neutral",
  className,
  ...props
}: ComponentProps<"span"> & { tone?: keyof typeof statusTones }) {
  return (
    <span
      data-slot="status-badge"
      className={cn("inline-flex items-center rounded-md px-2 py-1 text-xs font-medium", statusTones[tone], className)}
      {...props}
    />
  );
}

export { Badge, StatusBadge, badgeVariants };
