import { useRef, useState } from "react";
import type { ComponentProps, SubmitEvent } from "react";
import { useNavigate } from "react-router";
import { api } from "@/lib/api";
import { isDemo } from "@/lib/mode";

type Props = Omit<ComponentProps<"form">, "action" | "method" | "onSubmit"> & {
  endpoint: string;
  onPendingChange?: (pending: boolean) => void;
};

export function MutationForm({ endpoint, children, onPendingChange, ...props }: Props) {
  const navigate = useNavigate();
  const submitting = useRef(false);
  const [pending, setPending] = useState(false);
  const [error, setError] = useState("");

  async function submit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    if (submitting.current) return;
    submitting.current = true;
    setPending(true);
    onPendingChange?.(true);
    setError("");
    const payload = new URLSearchParams();
    for (const [key, value] of new FormData(event.currentTarget)) {
      if (typeof value === "string") payload.append(key, value);
    }
    try {
      const { redirect } = await api<{ redirect: string }>(endpoint, { method: "POST", body: payload });
      const location = new URL(redirect, window.location.origin);
      if (location.origin !== window.location.origin) throw new Error("Invalid return location.");
      if (isDemo) {
        await navigate(location.pathname + location.search);
      } else {
        window.location.assign(location.href);
        return;
      }
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : "The change could not be saved.");
    }
    submitting.current = false;
    setPending(false);
    onPendingChange?.(false);
  }

  return (
    <form {...props} method="post" action={isDemo ? undefined : endpoint} onSubmit={submit} aria-busy={pending}>
      {children}
      {pending && <p role="status" className="text-xs/5 text-muted-foreground">Working…</p>}
      {error && (
        <p role="alert" className="mb-5 rounded-lg border border-red-200 bg-red-50 p-4 text-[13px]/6 text-red-800">
          {error}
        </p>
      )}
    </form>
  );
}
