import { Alert } from "@/components/ui/feedback";

export function LoadState({ error }: { error?: string }) {
  return error
    ? <Alert variant="error" render={<p role="alert" />}>{error}</Alert>
    : <p role="status" className="text-xs/5 text-muted-foreground">Loading…</p>;
}
