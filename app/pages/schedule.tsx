import { SchedulerControl } from "../../components/scheduler-control";
import { Card } from "../../components/ui/card";
import { MutedText, PageHeading, SectionTitle } from "../../components/ui/typography";
import { isDemo } from "../../lib/mode";

export default function Schedule() {
  return (
    <>
      <PageHeading
        title="Schedule"
        description={!isDemo && "Install and manage Windows Task Scheduler from the website. No manual PowerShell commands required."}
      />

      {isDemo ? (
        <Card variant="panel" render={<section />}>
          <SectionTitle>Windows Task Scheduler</SectionTitle>
          <MutedText className="leading-6">
            The local Windows app can run daily or weekly price checks. Scraping and scheduling are local features.
          </MutedText>
        </Card>
      ) : <SchedulerControl />}
    </>
  );
}
