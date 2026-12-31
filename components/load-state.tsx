export function LoadState({ error }: { error?: string }) {
  return error
    ? <p role="alert" className="mb-5 rounded-lg border border-red-200 bg-red-50 p-4 text-[13px]/6 text-red-800">{error}</p>
    : <p role="status" className="text-xs/5 text-muted-foreground">Loading…</p>;
}
