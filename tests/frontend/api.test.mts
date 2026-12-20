import assert from "node:assert/strict";
import test, { type TestContext } from "node:test";
import { createServer } from "vite";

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
  return { chat, schedule, api };
}

test("demo chat and schedule are read-only and make no HTTP requests", async (t) => {
  const { chat, schedule } = await loadApis(t, "demo");
  const fetch = t.mock.method(globalThis, "fetch", async () => { throw new Error("Unexpected network request"); });

  const archive = await chat.listConversations();
  assert.ok(archive.length > 1);
  assert.equal(chat.initialConversation?.id, archive[0].id);
  assert.ok(await chat.getChatModelName(new AbortController().signal));
  const other = await chat.getConversation(archive[1].id);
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

test("local requests use the right proxy and preserve JSON, form and DELETE semantics", async (t) => {
  const { chat, schedule, api } = await loadApis(t, "test");
  const calls: { url: string; options?: RequestInit }[] = [];
  t.mock.method(globalThis, "fetch", async (url: string, options?: RequestInit) => {
    calls.push({ url, options });
    if (options?.method === "DELETE") return new Response(null, { status: 204 });
    return Response.json({ modelName: "Local GGUF" });
  });

  const { signal } = new AbortController();
  const turn = { conversationId: null, turnId: "test", message: "hello" };
  assert.equal(chat.initialConversation, null);
  assert.equal(await chat.getChatModelName(signal), "Local GGUF");
  await chat.sendChatRequest(turn, signal);
  await chat.deleteConversation("id/1");
  await schedule.updateSchedule({ operation: "run" });
  const form = new URLSearchParams({ name: "test" });
  await api("/api/mutations/save-item", { method: "POST", body: form });

  assert.deepEqual(calls.map(({ url, options }) => [url, options?.method ?? "GET"]), [
    ["/ai/health", "GET"],
    ["/ai/api/chat", "POST"],
    ["/ai/api/conversations/id%2F1", "DELETE"],
    ["/api/scheduler", "POST"],
    ["/api/mutations/save-item", "POST"],
  ]);
  assert.equal(calls[1].options?.body, JSON.stringify(turn));
  assert.equal(calls[1].options?.signal, signal);
  assert.equal(calls[3].options?.body, '{"operation":"run"}');
  assert.equal(calls[4].options?.body, form);
});
