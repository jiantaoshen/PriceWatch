import { cn } from "@/lib/utils";
import type { ComponentProps } from "react";

const controlClass =
  "w-full rounded-lg border border-[#cdd9e7] bg-white px-3 py-2.5 text-sm text-ink outline-none " +
  "focus:border-brand focus:ring-2 focus:ring-[#b5cce6] " +
  "disabled:cursor-not-allowed disabled:bg-slate-50 disabled:opacity-60";

export function Input({ className, type, ...props }: ComponentProps<"input">) {
  return (
    <input
      data-slot="input"
      className={cn(type === "checkbox" ? "size-4 shrink-0 accent-brand" : controlClass, className)}
      type={type}
      {...props}
    />
  );
}

export function Select({ className, ...props }: ComponentProps<"select">) {
  return <select data-slot="select" className={cn(controlClass, className)} {...props} />;
}
