import { ScrapeRuns } from "@/features/runs/scrape-runs";
import { isDemo } from "@/lib/mode";

export function Runs() {
  return (
    <>
      <header className="mb-6">
        <h1 className="mb-2 text-3xl font-semibold tracking-tight text-ink">Scrape runs</h1>
        <p className="max-w-3xl text-sm/6 text-muted-foreground">
          {isDemo
            ? "Sample scrape runs and store-level results."
            : "Recent crawler executions and their product results from SQLite."}
        </p>
      </header>
      <ScrapeRuns />
    </>
  );
}
