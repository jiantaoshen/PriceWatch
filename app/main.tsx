import { createRoot } from "react-dom/client";
import { BrowserRouter, Link, Route, Routes } from "react-router";
import { SiteHeader } from "../components/site-header";
import { LoadState } from "../components/load-state";
import { useApi } from "../lib/api";
import type { Capabilities } from "../lib/contracts";
import { isDemo } from "../lib/mode";
import { cx, ui } from "../lib/ui";
import Home from "./pages/products";
import ItemPage from "./pages/item";
import Notifications from "./pages/notifications";
import Runs from "./pages/runs";
import Schedule from "./pages/schedule";
import "./globals.css";

function App() {
  const capabilities = useApi<Capabilities>("/api/capabilities");
  const scheduler = capabilities?.data?.scheduler === true;

  return (
    <>
      <SiteHeader scheduler={isDemo || scheduler} connected={!isDemo && Boolean(capabilities?.data)} />
      <main className="mx-auto min-h-[calc(100vh-122px)] max-w-7xl px-4 py-7 md:px-6 md:py-10">
        {isDemo && (
          <aside aria-label="Portfolio demo" className={cx(ui.note, ui.infoNote)}>
            <strong>Portfolio demo</strong>
            <p>Explore sample data and try edits. Reloading resets your changes. Permanent saving is available in the local app.</p>
          </aside>
        )}
        <Routes>
          <Route path="/" element={<Home />} />
          <Route path="/items/:id" element={<ItemPage />} />
          <Route path="/runs" element={<Runs />} />
          <Route path="/notifications" element={<Notifications />} />
          <Route path="/schedule" element={isDemo || scheduler ? <Schedule /> : (
            <LoadState error={capabilities ? (capabilities.error ?? "Windows Task Scheduler is unavailable.") : undefined} />
          )} />
          <Route path="*" element={<p>Page not found. <Link className={ui.secondaryButton} to="/">Back to products</Link></p>} />
        </Routes>
      </main>
    </>
  );
}

createRoot(document.getElementById("root")!).render(
  <BrowserRouter>
    <App />
  </BrowserRouter>,
);
