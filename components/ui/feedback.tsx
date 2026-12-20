import { useRender } from "@base-ui/react/use-render";
import { cn } from "@/lib/utils";
import type { ComponentProps } from "react";

const alertVariants = {
  info: "border-line bg-[#f3f7fc] text-[#344968]",
  error: "border-red-200 bg-red-50 text-red-800",
  success: "border-green-200 bg-green-50 text-green-800",
};

export function Alert({
  variant = "info",
  render,
  className,
  ...props
}: useRender.ComponentProps<"div"> & { variant?: keyof typeof alertVariants }) {
  return useRender({
    defaultTagName: "div",
    render,
    props: {
      "data-slot": "alert",
      className: cn("mb-5 rounded-lg border p-4 text-[13px] leading-6", alertVariants[variant], className),
      ...props,
    },
  });
}

export function EmptyState({ className, ...props }: ComponentProps<"div">) {
  return (
    <div
      data-slot="empty-state"
      className={cn("rounded-xl border border-dashed border-line px-6 py-10 text-center text-sm text-muted-foreground", className)}
      {...props}
    />
  );
}
