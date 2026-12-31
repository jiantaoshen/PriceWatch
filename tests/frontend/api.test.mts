import assert from "node:assert/strict";
import test, { type TestContext } from "node:test";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router";
import { createServer } from "vite";
import { useDeleteDialog } from "../../components/use-delete-dialog.ts";

async function loadApis(t: TestContext, mode: "demo" | "test") {
  const vite = await createServer({
    mode,
    define: { "import.meta.env.VITE_API_BASE_URL": "undefined" },
    appType: "custom",
    server: { middlewareMode: true, ws: false, watch: null },
    optimizeDeps: { noDiscovery: true },
  });
  t.after(() => vite.close());
  const chat = await vite.ssrLoadModule("/features/chat/api.ts") as typeof import("../../features/chat/api.ts");
  const schedule = await vite.ssrLoadModule("/features/schedule/api.ts") as typeof import("../../features/schedule/api.ts");
  const { api } = await vite.ssrLoadModule("/lib/api.ts") as typeof import("../../lib/api.ts");
  return { chat, schedule, api, vite };
}

test("the archive scroll region is labelled by the sidebar heading", async (t) => {
  const { vite } = await loadApis(t, "test");
  const { ConversationSidebar } = await vite.ssrLoadModule("/features/chat/components/conversation-sidebar.tsx") as
    typeof import("../../features/chat/components/conversation-sidebar.tsx");
  const html = renderToStaticMarkup(createElement(ConversationSidebar, {
    activeConversationId: null, archiveRevision: 0, isConversationLoading: false,
    onSelectConversation() {}, onNewConversation() {},
  }));
  assert.match(html, /<h2 id="conversation-archive-title"/);
  assert.match(html, /<button[^>]*type="button"[^>]*aria-label="New conversation"/);
  assert.match(html, /<div role="region" aria-labelledby="conversation-archive-title"[^>]*overflow-y-auto/);
});

test("chat mode and command buttons never submit and are disabled during a turn", async (t) => {
  const { vite } = await loadApis(t, "test");
  const { ChatComposer } = await vite.ssrLoadModule("/features/chat/components/chat-composer.tsx") as
    typeof import("../../features/chat/components/chat-composer.tsx");
  const html = renderToStaticMarkup(createElement(ChatComposer, {
    value: "", mode: "fixed", isThinking: true, canSend: false,
    onChange() {}, onModeChange() {}, onSend() {},
  }));
  assert.match(html, /<button[^>]*aria-pressed="true"[^>]*>Fixed commands<\/button>/);
  assert.equal(html.match(/<button[^>]*type="button"[^>]*disabled=""/g)?.length, 6);
  assert.match(html, /<button[^>]*type="submit"[^>]*disabled=""/);
});

test("chat distinguishes senders with bubbles and accessible names without visible labels", async (t) => {
  const { vite } = await loadApis(t, "test");
  const { ConversationLog } = await vite.ssrLoadModule("/features/chat/components/conversation-log.tsx") as
    typeof import("../../features/chat/components/conversation-log.tsx");
  const archivedReply = { role: "assistant" as const, modelName: "Old model", content: "Found it" };
  const html = renderToStaticMarkup(createElement(ConversationLog, {
    messages: [{ role: "user", content: "Find notebook" }, archivedReply],
    isThinking: false, error: null,
  }));
  assert.match(html, /<article aria-label="Your message"[^>]*self-end[^>]*bg-brand/);
  assert.match(html, /<article aria-label="Assistant reply"[^>]*self-start[^>]*bg-muted/);
  assert.equal(html.replace(/<[^>]*>/g, ""), "Conversation logFind notebookFound it");
});

test("product preview shows the product name, target price and confirmation instructions", async (t) => {
  const { vite } = await loadApis(t, "test");
  const { ProductReply } = await vite.ssrLoadModule("/features/chat/components/product-reply.tsx") as
    typeof import("../../features/chat/components/product-reply.tsx");
  const draft = { id: "1", name: "Notebook Pro", url: "https://shop.example", store: "Shop", targetPrice: 20, currency: "SEK" };
  const html = renderToStaticMarkup(createElement(ProductReply, {
    action: { status: "preview", draft }, current: true, content: "",
  }));
  assert.match(html, /Notebook Pro/);
  assert.match(html, /Create product\?/);
  assert.match(html, /Target price/);
  assert.match(html, /Reply yes or ok to create this product\. Reply cancel to discard it\./);

  const original = { id: "item1", name: "Notebook", store: "Shop", archivedAt: null };
  const change = renderToStaticMarkup(createElement(ProductReply, {
    action: { status: "preview", operation: "change", original, draft }, current: true, content: "",
  }));
  assert.match(change, /Editing Notebook/);
  assert.match(change, /Save changes\?/);
  assert.match(change, /Reply yes or ok to save/);
  const deletion = renderToStaticMarkup(createElement(ProductReply, {
    action: { status: "preview", operation: "delete", original: { ...original, archivedAt: "now" },
      draft: { ...draft, targetPrice: null } }, current: true, content: "",
  }));
  assert.match(deletion, /Archived/);
  assert.match(deletion, /price history, scrape results and alerts/);
  assert.match(deletion, /Reply yes or ok to delete/);
  assert.doesNotMatch(deletion, /create this product|null kr/);

  const search = renderToStaticMarkup(createElement(ProductReply, {
    action: {
      status: "results", operation: "search", draft: null, selection: {
        hasNext: true, items: [{ ...draft, name: "Paper Notebook", currentPrice: 25, archivedAt: "now" }],
      },
    },
    current: true, content: "",
  }));
  assert.match(search, /Paper Notebook · Archived/);
  assert.match(search, /href="https:\/\/shop\.example\//);
  assert.match(search, /Current price<\/dt><dd>25 SEK/);
  assert.match(search, /Target price<\/dt><dd>20 SEK/);
  assert.match(search, /<code>next<\/code>/);
  assert.doesNotMatch(search, /Reply yes or ok/);
});

test("native delete dialogs block dismissal and announce busy state only during deletion", () => {
  function Confirmation({ pending }: { pending: boolean }) {
    return createElement("dialog", useDeleteDialog(true, pending, () => {}));
  }

  const ready = renderToStaticMarkup(createElement(Confirmation, { pending: false }));
  assert.match(ready, /closedby="any"/);
  assert.match(ready, /aria-busy="false"/);
  const busy = renderToStaticMarkup(createElement(Confirmation, { pending: true }));
  assert.match(busy, /closedby="none"/);
  assert.match(busy, /aria-busy="true"/);
});

test("collapsed product panels keep the add and edit forms mounted", async (t) => {
  const { api, vite } = await loadApis(t, "demo");
  const { AddItemPanel, ItemForm } = await vite.ssrLoadModule("/features/products/components/item-form.tsx") as
    typeof import("../../features/products/components/item-form.tsx");
  const { item } = await api<import("../../features/products/types.ts").ItemDetails>("/api/items/coffee");
  const add = renderToStaticMarkup(createElement(MemoryRouter, {}, createElement(AddItemPanel)));
  const edit = renderToStaticMarkup(createElement(MemoryRouter, {}, createElement(ItemForm, { id: item.id, item })));

  for (const html of [add, edit]) {
    assert.match(html, /^<details[^>]*><summary/);
    assert.doesNotMatch(html, /<details[^>]* open/);
    assert.match(html, /<\/summary>.*<form.*id="item-name".*<\/details>/s);
  }
  assert.match(add, /Add Item/);
  assert.match(add, /<button[^>]*type="submit"[^>]*>Add<\/button>/);
  assert.match(edit, /<button[^>]*type="submit"[^>]*form="save-item-form"[^>]*>Save Changes<\/button>/);
  assert.match(edit, /<button[^>]*type="submit"[^>]*form="archive-item-form"[^>]*>Archive Item<\/button>/);
  assert.match(edit, /<button[^>]*type="button"[^>]*aria-haspopup="dialog"/);
  assert.doesNotMatch(edit, /<dialog/);
  assert.ok(item.store && edit.split("</summary>")[0].includes(item.store));
  assert.ok(edit.includes(`value="${item.name}"`));
});

test("demo saves, edits and changes the product URL using only the listed price", async (t) => {
  const { api } = await loadApis(t, "demo");
  const body = new URLSearchParams({
    name: "Coffee", currency: "SEK", target_price: "120", store: "Shop", url: "https://shop.example/coffee",
  });
  const save = () => api<{ redirect: string }>("/api/mutations/save-item", { method: "POST", body });
  const { redirect } = await save();
  const read = () => api<import("../../features/products/types.ts").ItemDetails>(`/api${redirect}`);
  const { item } = await read();
  assert.deepEqual([item.current_price, item.previous_price, item.lowest_price], [null, null, null]);
  assert.equal(item.target_price, 120);
  assert.equal(item.archived_at, null);
  body.set("id", item.id);
  body.set("listing_revision", String(item.listing_revision));
  body.set("note", "Updated");
  await save();
  assert.deepEqual((await read()).item, { ...item, note: "Updated" });
  body.set("url", "https://shop.example/coffee-large");
  await save();
  const replaced = await read();
  assert.equal(replaced.item.url, body.get("url"));
  assert.equal(replaced.item.listing_revision, 1);
  await assert.rejects(save, /store or URL changed/);
  assert.equal(replaced.item.target_price, 120);

  const options = { method: "POST", body: new URLSearchParams({ id: item.id }) };
  assert.deepEqual(await api("/api/mutations/archive-item", options), { redirect: "/product" });
  assert.ok((await read()).item.archived_at);
  assert.deepEqual(await api("/api/mutations/restore-item", options), { redirect: "/product" });
  const restored = await read();
  assert.equal(restored.item.archived_at, null);
  assert.equal(restored.item.url, replaced.item.url);
});

test("price history shows the latest price and optional target only with valid observations", async (t) => {
  const { vite } = await loadApis(t, "test");
  const { PriceChart } = await vite.ssrLoadModule("/features/products/components/price-chart.tsx") as
    typeof import("../../features/products/components/price-chart.tsx");
  const props = {
    points: [{ recorded_at: "2026-03-18T00:00:00Z", price: 119 }],
    currentPrice: 119, target: 120, currency: "SEK",
  };
  const chart = renderToStaticMarkup(createElement(PriceChart, props));
  assert.match(chart, /Latest best: 119 SEK/);
  assert.match(chart, /Target: 120 SEK/);
  assert.doesNotMatch(renderToStaticMarkup(createElement(PriceChart, { ...props, target: null })), /Target:/);
  const empty = renderToStaticMarkup(createElement(PriceChart, { ...props, points: [] }));
  assert.match(empty, /No lowest-price history yet/);
  assert.doesNotMatch(empty, /Latest best:|Target:/);
});

test("the product table labels five columns and highlights prices at or below target", async (t) => {
  const { api, vite } = await loadApis(t, "demo");
  const { ProductList } = await vite.ssrLoadModule("/features/products/components/product-list.tsx") as
    typeof import("../../features/products/components/product-list.tsx");
  const data = await api<import("../../features/products/types.ts").ProductListData>("/api/products");
  const html = renderToStaticMarkup(createElement(MemoryRouter, {}, createElement(ProductList, { data })));
  assert.match(html, /<table\b[^>]*aria-label="Products"/);
  assert.equal(html.match(/<th scope="col"/g)?.length, 5);
  const rows = [...html.matchAll(/<tr\b[^>]*>(.*?)<\/tr>/gs)].slice(1);
  assert.equal(rows.length, data.items.length);
  rows.forEach(([, row], index) => {
    assert.equal(row.match(/<td\b/g)?.length, 5);
    assert.equal(row.includes("text-price-good"), data.items[index].belowTarget);
  });
});

test("pagination labels each link and keeps the selected run only when paging results", async (t) => {
  const { vite } = await loadApis(t, "test");
  const { TablePagination } = await vite.ssrLoadModule("/components/table-pagination.tsx") as
    typeof import("../../components/table-pagination.tsx");
  const router = { initialEntries: ["/runs?page=2&id=run-1&resultsPage=2&extra=keep"] };
  const results = renderToStaticMarkup(createElement(MemoryRouter, router, createElement(TablePagination, {
    pagination: { page: 2, hasNext: true }, label: "Run results pagination", param: "resultsPage",
  })));
  assert.match(results, /<nav[^>]*aria-label="Run results pagination"[^>]*><ul\b/);
  assert.equal(results.match(/<li><a\b/g)?.length, 3);
  assert.match(results, /<a[^>]*rel="prev"[^>]*aria-label="Go to previous page"/);
  assert.match(results, /<a[^>]*aria-current="page"[^>]*aria-label="Page 2"/);
  assert.match(results, /<a[^>]*rel="next"[^>]*aria-label="Go to next page"/);
  assert.ok(results.includes('href="/runs?page=2&amp;id=run-1&amp;extra=keep"'));
  assert.ok(results.includes('href="/runs?page=2&amp;id=run-1&amp;resultsPage=3&amp;extra=keep"'));

  function renderRuns(page: number, hasNext: boolean) {
    return renderToStaticMarkup(createElement(MemoryRouter, router, createElement(TablePagination, {
      pagination: { page, hasNext }, label: "Scrape runs pagination", resetParams: ["id", "resultsPage"],
    })));
  }
  const runs = renderRuns(2, true);
  assert.ok(runs.includes('href="/runs?extra=keep"'));
  assert.ok(runs.includes('href="/runs?page=3&amp;extra=keep"'));
  assert.equal(renderRuns(1, false), "");
  assert.doesNotMatch(renderRuns(1, true), /rel="prev"/);
  assert.doesNotMatch(renderRuns(3, false), /rel="next"/);
});

test("demo deletion removes only the selected product, its alerts and its run details", async (t) => {
  const { api } = await loadApis(t, "demo");
  const run = () => api<import("../../features/runs/types.ts").RunsData>("/api/runs?id=sample-run-1");
  const alerts = () => api<{ items: { id: string }[] }>("/api/notifications");
  const before = await run();
  const notifications = await alerts();
  const options = { method: "POST", body: new URLSearchParams({ id: "coffee" }) };
  await api("/api/mutations/archive-item", options);
  assert.deepEqual(await api("/api/mutations/delete-item", options), { redirect: "/product" });
  await assert.rejects(api("/api/items/coffee"), /Item not found/);
  await assert.rejects(api("/api/mutations/delete-item", options), /Item not found/);
  const after = await run();
  assert.deepEqual(after.runs, before.runs);
  assert.deepEqual(after.results?.items, before.results!.items.filter(({ id }) => id !== "coffee-result-0"));
  assert.deepEqual((await alerts()).items, notifications.items.filter(({ id }) => id !== "coffee-alert"));
});

test("demo combines archive and target filters before searching and sorting", async (t) => {
  const { api } = await loadApis(t, "demo");
  const ids = async (query = "") => {
    const data = await api<import("../../features/products/types.ts").ProductListData>(`/api/products?${query}`);
    return data.items.map(({ item }) => item.id);
  };
  await api("/api/mutations/archive-item", { method: "POST", body: new URLSearchParams({ id: "coffee" }) });
  await api("/api/mutations/archive-item", { method: "POST", body: new URLSearchParams({ id: "headphones" }) });
  assert.deepEqual(await ids("sort=price"), ["keyboard", "lamp", "monitor"]);
  assert.deepEqual(await ids("filter=below&sort=price"), ["keyboard", "lamp"]);
  assert.deepEqual(await ids("filter=archived&sort=price"), ["coffee", "scale", "headphones"]);
  assert.deepEqual(await ids("filter=below&filter=archived&sort=price"), ["coffee"]);
  assert.deepEqual(await ids("filter=archived&filter=below&q=northline"), []);
});

test("demo counts large price drops as successes and keeps failed attempts out of history", async (t) => {
  const { api } = await loadApis(t, "demo");
  const run = (id: number) => api<import("../../features/runs/types.ts").RunsData>(`/api/runs?id=sample-run-${id}`);
  const details = (id: string) => api<import("../../features/products/types.ts").ItemDetails>(`/api/items/${id}`);
  const latest = await run(1);
  assert.deepEqual(latest.stats, { total: 3, successful: 5, failed: 0 });
  assert.equal(latest.results?.items.find((result) => result.id === "keyboard-result-0")?.result_status, "Success");
  const { item } = await details("keyboard");
  assert.deepEqual([item.current_price, item.previous_price, item.lowest_price], [99, 949, 99]);
  const lamp = await details("lamp");
  assert.equal(lamp.item.previous_price, 479);

  const mixed = await run(3);
  const summary = mixed.runs.items.find((row) => row.id === mixed.selectedId);
  assert.equal(summary?.status, "Partial");
  assert.equal(summary.successful, 4);
  assert.equal(summary.failed, 1);
  const failure = mixed.results?.items.find((result) => result.result_status === "Failed");
  assert.equal(failure?.error, "Product page timed out.");
  assert.ok(!(await details("monitor")).bestHistory.some((entry) => entry.recorded_at === failure.observed_at));
});

test("demo chart keeps all prices beyond 80 observations in chronological order", async (t) => {
  const { api, vite } = await loadApis(t, "demo");
  const { products } = await vite.ssrLoadModule("/lib/demo/data.ts") as typeof import("../../lib/demo/data.ts");
  const { history } = products.get("coffee")!;
  history.splice(0, history.length, ...Array.from({ length: 83 }, (_, index) => ({
    recorded_at: new Date(Date.UTC(2026, 9, 1 - index)).toISOString(),
    price: 100 + index,
  })));
  const { bestHistory } = await api<import("../../features/products/types.ts").ItemDetails>("/api/items/coffee");
  assert.equal(bestHistory.length, 83);
  assert.equal(bestHistory[0].price, 182);
  assert.equal(bestHistory[1].price, 181);
  assert.equal(bestHistory.at(-1)?.price, 100);
  assert.equal(history[0].price, 100);
});

test("demo chat and schedule are read-only and make no HTTP requests", async (t) => {
  const { chat, schedule, api } = await loadApis(t, "demo");
  const fetch = t.mock.method(globalThis, "fetch", async () => { throw new Error("Unexpected network request"); });

  const { page, items: archive, hasNext } = await chat.listConversations();
  assert.equal(page, 1);
  assert.equal(hasNext, false);
  assert.deepEqual(await chat.listConversations(2), { page: 2, items: [], hasNext: false });
  assert.equal(archive.length, 3);
  assert.equal(chat.initialConversation?.id, archive[0].id);
  for (const example of archive) {
    const { messages } = await chat.getConversation(example.id);
    assert.match(messages[0].content, /^Track .*https:\/\/[a-z]+\.example\//);
    assert.equal(messages.at(-3)?.productAction?.status, "preview");
    assert.equal(messages.at(-2)?.content, "ok");
    const result = messages.at(-1)?.productAction;
    assert.equal(result?.status, "created");
    assert.ok(result.draft);
    const { id, name, url, store, targetPrice } = result.draft;
    const product = await api<import("../../features/products/types.ts").ItemDetails>(`/api/items/${id}`);
    assert.equal(product.item.name, name);
    assert.equal(product.item.url, url);
    assert.equal(product.item.store, store);
    assert.equal(Number(product.item.target_price), targetPrice);
  }

  const other = await chat.getConversation(archive[1].id);
  assert.equal(other.messages[1].productAction?.status, "incomplete");
  const adjustment = await chat.getConversation(archive[2].id);
  assert.equal(adjustment.messages[1].productAction?.draft?.targetPrice, 1000);
  assert.equal(adjustment.messages[3].productAction?.draft?.targetPrice, 900);
  assert.equal(other.messages.length, archive[1].messageCount);
  await assert.rejects(chat.deleteConversation(other.id), /read-only/);
  await assert.rejects(chat.sendChatRequest({ conversationId: other.id, turnId: "test", message: "Hello" }), /read-only/);

  const task = await schedule.getSchedule();
  assert.equal(task.state, "Ready");
  assert.equal(task.frequency, "weekly");
  for (const operation of ["run", "stop", "disable", "enable", "remove"] as const) {
    await assert.rejects(schedule.updateSchedule({ operation }), /local app/);
  }
  await assert.rejects(schedule.updateSchedule({ operation: "save", frequency: "daily", at: "12:00", days: [] }), /local app/);
  assert.equal(fetch.mock.callCount(), 0);
});

test("the schedule keeps its heading hierarchy and load states are announced", async (t) => {
  const { vite } = await loadApis(t, "test");
  const { Schedule } = await vite.ssrLoadModule("/app/pages/schedule.tsx") as typeof import("../../app/pages/schedule.tsx");
  const { LoadState } = await vite.ssrLoadModule("/components/load-state.tsx") as typeof import("../../components/load-state.tsx");
  const html = renderToStaticMarkup(createElement(Schedule));
  assert.match(html, /<h1\b[^>]*>Schedule<\/h1>/);
  assert.match(html, /<h2\b[^>]*>Windows Task Scheduler<\/h2>/);
  assert.match(html, /<h2\b[^>]*>Create automatic schedule<\/h2>/);
  assert.match(renderToStaticMarkup(createElement(LoadState, {})), /<p\b[^>]*role="status"[^>]*>Loading…<\/p>/);
  const failed = renderToStaticMarkup(createElement(LoadState, { error: "Could not load" }));
  assert.match(failed, /<p\b[^>]*role="alert"[^>]*>Could not load<\/p>/);
});

test("the schedule shows All and seven weekdays and prevents saving an empty selection", async (t) => {
  const { vite } = await loadApis(t, "test");
  const { ScheduleForm } = await vite.ssrLoadModule("/features/schedule/schedule-form.tsx") as
    typeof import("../../features/schedule/schedule-form.tsx");
  const { useSchedule } = await vite.ssrLoadModule("/features/schedule/use-schedule.ts") as
    typeof import("../../features/schedule/use-schedule.ts");

  function Schedule({ days }: { days?: string[] }) {
    const { form } = useSchedule();
    if (days && form.schedule.days !== days) form.editSchedule({ days });
    return createElement(ScheduleForm, { ...form, locked: false });
  }

  const daily = renderToStaticMarkup(createElement(Schedule));
  assert.doesNotMatch(daily, /<select/);
  assert.match(daily, /All<\/label>/);
  assert.equal(daily.match(/type="checkbox"[^>]* checked/g)?.length, 8);

  const weekly = renderToStaticMarkup(createElement(Schedule, { days: ["Monday", "Friday"] }));
  assert.equal(weekly.match(/type="checkbox"/g)?.length, 8);
  assert.equal(weekly.match(/type="checkbox"[^>]* checked/g)?.length, 2);
  assert.doesNotMatch(weekly, /<button[^>]* disabled=""/);

  const empty = renderToStaticMarkup(createElement(Schedule, { days: [] }));
  assert.doesNotMatch(empty, / checked/);
  assert.match(empty, /<button[^>]* disabled=""/);
});

test("archive requests forward page numbers and allow cancellation", async (t) => {
  const { chat } = await loadApis(t, "test");
  const controller = new AbortController();
  const second = { page: 2, items: [], hasNext: false };
  const fetch = t.mock.method(globalThis, "fetch", async (url: string, options?: RequestInit) => {
    assert.equal(url, "/ai/api/conversations?page=2");
    assert.equal(options?.signal, controller.signal);
    options?.signal?.throwIfAborted();
    return Response.json(second);
  });
  assert.deepEqual(await chat.listConversations(2, controller.signal), second);
  controller.abort();
  await assert.rejects(chat.listConversations(2, controller.signal), { name: "AbortError" });
  assert.equal(fetch.mock.callCount(), 2);
});

test("local requests use the right proxy and preserve JSON, form and DELETE semantics", async (t) => {
  const { chat, schedule, api } = await loadApis(t, "test");
  const calls: { url: string; options?: RequestInit }[] = [];
  t.mock.method(globalThis, "fetch", async (url: string, options?: RequestInit) => {
    calls.push({ url, options });
    if (options?.method === "DELETE") return new Response(null, { status: 204 });
    return Response.json({});
  });

  const { signal } = new AbortController();
  const turn = { conversationId: null, turnId: "test", message: "hello" };
  assert.equal(chat.initialConversation, null);
  await chat.sendChatRequest(turn, signal);
  await chat.deleteConversation("id/1");
  await schedule.updateSchedule({ operation: "run" });
  const form = new URLSearchParams({ name: "test" });
  await api("/api/mutations/save-item", { method: "POST", body: form });

  assert.deepEqual(calls.map(({ url, options }) => [url, options?.method ?? "GET"]), [
    ["/ai/api/chat", "POST"],
    ["/ai/api/conversations/id%2F1", "DELETE"],
    ["/api/scheduler", "POST"],
    ["/api/mutations/save-item", "POST"],
  ]);
  assert.equal(calls[0].options?.body, JSON.stringify(turn));
  assert.equal(calls[0].options?.signal, signal);
  assert.equal(calls[2].options?.body, '{"operation":"run"}');
  assert.equal(calls[3].options?.body, form);
});
