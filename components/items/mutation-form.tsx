import { useRef, useState } from "react";
import type { ComponentProps, SubmitEvent } from "react";
import { useNavigate } from "react-router";
import { api } from "../../lib/api";
import { isDemo } from "../../lib/mode";
import { cx, ui } from "../../lib/ui";

type Props = Omit<ComponentProps<"form">, "action" | "method" | "onSubmit"> & { endpoint: string };

export function MutationForm({ endpoint, children, ...props }: Props) {
  const navigate = useNavigate();
  const submitting = useRef(false);
  const [pending, setPending] = useState(false);
  const [error, setError] = useState("");

  async function submit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    if (submitting.current) return;
    submitting.current = true;
    setPending(true);
    setError("");
    const payload = new URLSearchParams();
    for (const [key, value] of new FormData(event.currentTarget)) {
      if (typeof value === "string") payload.append(key, value);
    }
    try {
      const { redirect } = await api<{ redirect: string }>(endpoint, { method: "POST", body: payload });
      const location = new URL(redirect, window.location.origin);
      if (location.origin !== window.location.origin) throw new Error("Invalid return location.");
      if (location.pathname === "/") location.pathname = "/product";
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
  }

  return (
    <form {...props} method="post" action={isDemo ? undefined : endpoint} onSubmit={submit} aria-busy={pending}>
      {children}
      {pending && <p role="status" className={ui.small}>Working…</p>}
      {error && <p role="alert" className={cx(ui.note, ui.errorNote)}>{error}</p>}
    </form>
  );
}
