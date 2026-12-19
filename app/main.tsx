import { createRoot } from "react-dom/client";
import { BrowserRouter, Link, Outlet, Route, Routes, useMatch, useOutletContext } from "react-router";
import { SiteHeader } from "../components/site-header";
import { LoadState } from "../components/load-state";
import { useApi } from "../lib/api";
import type { Capabilities } from "../lib/contracts";
import { isDemo } from "../lib/mode";
import { cx, ui } from "../lib/ui";
import ChatPage from "./pages/chat";
import Products from "./pages/products";
import ItemPage from "./pages/item";
import Notifications from "./pages/notifications";
import Runs from "./pages/runs";
import Schedule from "./pages/schedule";
import "./globals.css";

type CapabilityState = ReturnType<typeof useApi<Capabilities>>;

function SiteLayout() {
  const capabilities = useApi<Capabilities>("/api/capabilities");
  const scheduler = capabilities?.data?.scheduler === true;
  const isChat = useMatch("/") !== null;
  const mainClass = isChat
    ? "chat-theme isolate flex flex-1 flex-col bg-muted p-4 text-foreground xl:min-h-[34rem] xl:basis-0"
    : "mx-auto min-h-[calc(100vh-122px)] w-full max-w-7xl px-4 py-7 md:px-6 md:py-10";

  return (
    <div className="flex min-h-dvh flex-col">
      <SiteHeader scheduler={isDemo || scheduler} connected={!isDemo && Boolean(capabilities?.data)} />
      <main className={mainClass}>
        {isDemo && !isChat && (
          <aside aria-label="Portfolio demo" className={cx(ui.note, ui.infoNote)}>
            <strong>Portfolio demo</strong>
            <p>Explore sample data and try edits. Reloading resets your changes. Permanent saving is available in the local app.</p>
          </aside>
        )}
        <Outlet context={capabilities} />
      </main>
    </div>
  );
}

function ScheduleRoute() {
  const capabilities = useOutletContext<CapabilityState>();
  if (isDemo || capabilities?.data?.scheduler === true) return <Schedule />;
  return <LoadState error={capabilities ? (capabilities.error ?? "Windows Task Scheduler is unavailable.") : undefined} />;
}

createRoot(document.getElementById("root")!).render(
  <BrowserRouter>
    <Routes>
      <Route element={<SiteLayout />}>
        <Route index element={<ChatPage />} />
        <Route path="product" element={<Products />} />
        <Route path="items/:id" element={<ItemPage />} />
        <Route path="runs" element={<Runs />} />
        <Route path="notifications" element={<Notifications />} />
        <Route path="schedule" element={<ScheduleRoute />} />
        <Route path="*" element={<p>Page not found. <Link className={ui.secondaryButton} to="/product">Back to products</Link></p>} />
      </Route>
    </Routes>
  </BrowserRouter>,
);
