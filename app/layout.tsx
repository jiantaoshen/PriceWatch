import { Outlet, useMatch } from "react-router";
import { SiteHeader } from "@/components/site-header";
import { Alert } from "@/components/ui/feedback";
import { useApi } from "@/lib/api";
import type { Capabilities } from "@/lib/contracts";
import { isDemo } from "@/lib/mode";
import { cn } from "@/lib/utils";

export type CapabilityState = ReturnType<typeof useApi<Capabilities>>;

export function SiteLayout() {
  const capabilities = useApi<Capabilities>("/api/capabilities");
  const scheduler = capabilities?.data?.scheduler === true;
  const isChat = useMatch("/") !== null;
  const mainClass = cn(
    "mx-auto w-full max-w-7xl px-4 md:px-6",
    isChat
      ? "isolate flex flex-1 flex-col py-4 xl:min-h-[34rem] xl:basis-0"
      : "min-h-[calc(100vh-122px)] py-7 md:py-10",
  );

  return (
    <div className="flex min-h-dvh flex-col">
      <SiteHeader scheduler={isDemo || scheduler} connected={!isDemo && Boolean(capabilities?.data)} />
      <main className={mainClass}>
        {isDemo && !isChat && (
          <Alert render={<aside aria-label="Portfolio demo" />}>
            <strong>Portfolio demo</strong>
            <p>Explore sample data and try edits. Reloading resets your changes. Permanent saving is available in the local app.</p>
          </Alert>
        )}
        <Outlet context={capabilities} />
      </main>
    </div>
  );
}
