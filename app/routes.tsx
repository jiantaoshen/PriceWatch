import { Link, Route, Routes, useOutletContext } from "react-router";
import { SiteLayout, type CapabilityState } from "./layout";
import { LoadState } from "@/components/load-state";
import { isDemo } from "@/lib/mode";
import { ChatPage } from "./pages/chat";
import { Products } from "./pages/products";
import { ItemPage } from "./pages/item";
import { Notifications } from "./pages/notifications";
import { Runs } from "./pages/runs";
import { Schedule } from "./pages/schedule";

function ScheduleRoute() {
  const capabilities = useOutletContext<CapabilityState>();
  if (isDemo || capabilities?.data?.scheduler === true) return <Schedule />;
  return <LoadState error={capabilities ? (capabilities.error ?? "Windows Task Scheduler is unavailable.") : undefined} />;
}

export function AppRoutes() {
  return (
    <Routes>
      <Route element={<SiteLayout />}>
        <Route index element={<ChatPage />} />
        <Route path="product" element={<Products />} />
        <Route path="items/:id" element={<ItemPage />} />
        <Route path="runs" element={<Runs />} />
        <Route path="notifications" element={<Notifications />} />
        <Route path="schedule" element={<ScheduleRoute />} />
        <Route path="*" element={(
          <p>
            Page not found.{" "}
            <Link to="/product" className="inline-block rounded-lg border border-line bg-white px-4 py-2.5 text-[13px] font-semibold text-ink hover:bg-soft focus-visible:outline-brand">
              Back to products
            </Link>
          </p>
        )} />
      </Route>
    </Routes>
  );
}
