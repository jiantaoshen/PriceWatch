import { PageHeading } from "@/components/ui/typography";
import { ScrapeRuns } from "@/features/runs/scrape-runs";
import { isDemo } from "@/lib/mode";

export function Runs() {
  return (
    <>
      <PageHeading
        title="Scrape runs"
        description={isDemo
          ? "Sample scrape runs and store-level results."
          : "Recent crawler executions and their product results from SQLite."}
      />
      <ScrapeRuns />
    </>
  );
}
