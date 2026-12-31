import { PriceAlerts } from "@/features/notifications/price-alerts";
import { isDemo } from "@/lib/mode";

export function Notifications() {
  return (
    <>
      <header className="mb-6">
        <h1 className="mb-2 text-3xl font-semibold tracking-tight text-ink">Windows notifications</h1>
        <p className="max-w-3xl text-sm/6 text-muted-foreground">
          {isDemo
            ? "Sample price alerts. Sending desktop notifications requires the local Windows app."
            : "Automatic local alerts when a newly accepted scraped best price is at or below its target. Each best-price state is alerted at most once."}
        </p>
      </header>
      <PriceAlerts />
    </>
  );
}
