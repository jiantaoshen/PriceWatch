import assert from "node:assert/strict";
import test from "node:test";
import { buildPrompt, cases, matches, parseCall, summarize } from "./qwen-tool-calling.eval.mts";

const xml = "<tool_call>\n<function=get>\n<parameter=id>\nP05\n</parameter>\n</function>\n</tool_call>";

test("all 40 cases use the Qwen3.5 catalog and seven tools", () => {
  assert.equal(cases.length, 40);
  assert.equal(new Set(cases.map(([id]) => id)).size, 40);
  const prompt = buildPrompt("Hello", false);
  assert.equal(prompt.match(/^P0[1-8] \| /gm)?.length, 8);
  assert.equal(prompt.match(/^\{"type":"function"/gm)?.length, 7);
  assert.ok(prompt.includes("<function=example_function_name>"));
});

test("Qwen3.5 prompts end with an open or empty thinking block", () => {
  assert.ok(buildPrompt("Hello", true).endsWith("assistant\n<think>\n"));
  assert.ok(buildPrompt("Hello", false).endsWith("assistant\n<think>\n\n</think>\n\n"));
});

test("score only the final call, reject mixed, truncated and multiple calls", () => {
  assert.ok(matches(parseCall(xml, false), "get", { id: "P05" }));
  assert.ok(matches(parseCall("draft</think>\n" + xml, true), "get", { id: "P05" }));
  assert.ok(matches(parseCall("Plain text", false), "none", {}));
  assert.equal(parseCall(xml, true), null);
  assert.equal(parseCall(xml + xml, false), null);
  assert.equal(parseCall("Example: " + xml, false), null);
  assert.equal(parseCall(xml.slice(0, -4), false), null);
  assert.equal(parseCall(xml.replace("function=get", "function=unknown"), false), null);
});

test("XML changes require exactly the expected numeric arguments", () => {
  const expected = { id: "P02", percent: -20 };
  const change = "<tool_call><function=change><parameter=id>P02</parameter>"
    + "<parameter=percent>-20</parameter></function></tool_call>";
  assert.ok(matches(parseCall(change, false), "change", expected));
  assert.equal(parseCall(change.replace("-20", "20%"), false), null);
  const extraTarget = change.replace("</function>", "<parameter=target>440</parameter></function>");
  assert.equal(matches(parseCall(extraTarget, false), "change", expected), false);
});

test("the report distinguishes correct IDs, redundant arguments and truncation", () => {
  const expected = { tool: "change", fields: { id: "P01", target: 400 } };
  const observed = { tool: "change", fields: { ...expected.fields, currency: "SEK" } };
  const summary = summarize([
    { id: "C1", request: "", expected, observed, passed: false, stopType: "eos", milliseconds: 300 },
    { id: "C2", request: "", expected, observed: null, passed: false, stopType: "limit", milliseconds: 100 },
  ]);
  assert.equal(summary.truncated, 1);
  assert.equal(summary.medianMs, 200);
  assert.equal(summary.p90Ms, 300);
  assert.equal(summary.correctActions, 1);
  assert.deepEqual(summary.byType.C, { passes: 0, total: 2 });
  assert.deepEqual(summary.productIds, { correct: 1, total: 2 });
  assert.deepEqual(summary.arguments, { requested: 1, exact: 0, total: 2 });
});
