import { useLayoutEffect, useRef, type ComponentProps } from "react";

export function useDeleteDialog(open: boolean, pending: boolean, onDismiss: () => void) {
  const ref = useRef<HTMLDialogElement>(null);
  const trigger = useRef<HTMLElement | null>(null);

  useLayoutEffect(() => {
    const dialog = ref.current;
    if (!dialog || !open) return;
    if (!dialog.open) {
      trigger.current = document.activeElement instanceof HTMLElement ? document.activeElement : null;
      dialog.showModal();
    }

    // Both actions are disabled while deleting. Return to Cancel after a failure.
    if (pending) dialog.focus();
    else dialog.querySelector("button")?.focus();
  }, [open, pending]);

  return {
    ref,
    "aria-busy": pending,
    closedby: pending ? "none" : "any",
    onCancel(event) {
      if (pending) event.preventDefault();
    },
    onClose(event) {
      // Some platform close requests cannot be canceled on older browsers.
      if (pending) {
        if (event.currentTarget.isConnected) event.currentTarget.showModal();
        return;
      }
      trigger.current?.focus({ preventScroll: true });
      onDismiss();
    },
    onClick(event) {
      // Older browsers without closedby send backdrop clicks to the dialog itself.
      const dialog = event.currentTarget;
      if (!pending && event.target === dialog && !("closedBy" in HTMLDialogElement.prototype)) dialog.close();
    },
    onKeyDown(event) {
      if (pending && event.key === "Escape") event.preventDefault();
      if (event.key !== "Tab") return;

      const buttons = event.currentTarget.querySelectorAll<HTMLButtonElement>("button:enabled");
      const first = buttons[0];
      const last = buttons[buttons.length - 1];
      if (!first || event.target === (event.shiftKey ? first : last)) {
        event.preventDefault();
        (event.shiftKey ? last : first)?.focus();
      }
    },
  } satisfies ComponentProps<"dialog">;
}
