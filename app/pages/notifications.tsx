import { PageHeading } from "@/components/ui/typography";
import { PriceAlerts } from "@/features/notifications/price-alerts";
import { isDemo } from "@/lib/mode";

export default function Notifications() {
  return (
    <>
      <PageHeading
        title="Windows notifications"
        description={isDemo
          ? "Sample price alerts. Sending desktop notifications requires the local Windows app."
          : "Automatic local alerts when a newly accepted scraped best price is at or below its target. Each best-price state is alerted at most once."}
      />
      <PriceAlerts />
    </>
  );
}
