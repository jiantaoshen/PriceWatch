import { Alert } from "@/components/ui/feedback";
import { MutedText } from "@/components/ui/typography";

export function LoadState({ error }: { error?: string }) {
  return error
    ? <Alert variant="error" render={<p role="alert" />}>{error}</Alert>
    : <MutedText size="xs" role="status">Loading…</MutedText>;
}
