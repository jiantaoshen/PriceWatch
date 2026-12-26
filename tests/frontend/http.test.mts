import assert from "node:assert/strict";
import test from "node:test";
import { jsonPost, request, requestJson } from "../../lib/http.ts";

test("HTTP errors use Problem Details and hide proxy diagnostics", async (t) => {
  const fetch = t.mock.method(globalThis, "fetch");
  fetch.mock.mockImplementationOnce(async () => Response.json({ title: "Invalid item" }, {
    status: 400, headers: { "content-type": "application/problem+json" },
  }));
  await assert.rejects(requestJson("/products"), /Invalid item/);
  fetch.mock.mockImplementationOnce(async () => Response.json({ detail: "Invalid turn", title: "Conflict", traceId: "test" }, {
    status: 409, headers: { "content-type": "application/problem+json" },
  }));
  await assert.rejects(requestJson("/chat"), { message: "Invalid turn" });
  fetch.mock.mockImplementationOnce(async () => new Response("private proxy diagnostics", { status: 502 }));
  await assert.rejects(requestJson("/products"), { message: "Request failed (HTTP 502)." });
});

test("JSON requests preserve cancellation and DELETE accepts no content", async (t) => {
  const { signal } = new AbortController();
  const options = jsonPost({ message: "hello" }, signal);
  assert.equal(options.signal, signal);
  assert.equal(options.body, '{"message":"hello"}');
  const fetch = t.mock.method(globalThis, "fetch", async () => new Response(null, { status: 204 }));
  await request("/conversation", { method: "DELETE" });
  fetch.mock.mockImplementationOnce(async () => new Response("<html>", { headers: { "content-type": "text/html" } }));
  await assert.rejects(requestJson("/products"), /did not return JSON/);
});
