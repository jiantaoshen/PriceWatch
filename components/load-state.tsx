import { cx, ui } from "../lib/ui";

export function LoadState({ error }: { error?: string }) {
  return error
    ? <p role="alert" className={cx(ui.note, ui.errorNote)}>{error}</p>
    : <p role="status" className={ui.small}>Loading…</p>;
}
