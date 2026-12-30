import assert from "node:assert/strict";
import test from "node:test";
import { buildPrompt, cases, matches, parseCall, summarize } from "./qwen-tool-calling.eval.mts";

const json = '<tool_call>\n{"name":"get","arguments":{"id":"P05"}}\n</tool_call>';
const xml = "<tool_call>\n<function=get>\n<parameter=id>\nP05\n</parameter>\n</function>\n</tool_call>";

test("the 40 cases use the same catalog and seven tools in both formats", () => {
  assert.equal(cases.length, 40);
  assert.equal(new Set(cases.map(([id]) => id)).size, 40);
  const prompts = [buildPrompt("Hello", false, "qwen3", false), buildPrompt("Hello", false)];
  for (const prompt of prompts) {
    assert.equal(prompt.match(/^P0[1-8] \| /gm)?.length, 8);
    assert.equal(prompt.match(/^\{"type":"function"/gm)?.length, 7);
  }
  assert.match(prompts[0], /<\|im_start\|>assistant\n$/);
  assert.throws(() => buildPrompt("Hello", true, "qwen3", false), /does not support/);
});

test("switchable templates end with an open or empty thinking block", () => {
  for (const family of ["qwen3", "qwen35"] as const) {
    assert.ok(buildPrompt("Hello", true, family).endsWith("assistant\n<think>\n"));
    assert.ok(buildPrompt("Hello", false, family).endsWith("assistant\n<think>\n\n</think>\n\n"));
  }
});

test("score only the final call, reject mixed, truncated and multiple calls", () => {
  for (const [family, call] of [["qwen3", json], ["qwen35", xml]] as const) {
    assert.ok(matches(parseCall(call, false, family), "get", { id: "P05" }));
    assert.ok(matches(parseCall("draft</think>\n" + call, true, family), "get", { id: "P05" }));
    assert.ok(matches(parseCall("Plain text", false, family), "none", {}));
    assert.equal(parseCall(call, true, family), null);
    assert.equal(parseCall(call + call, false, family), null);
    assert.equal(parseCall("Example: " + call, false, family), null);
    assert.equal(parseCall(call.slice(0, -4), false, family), null);
    assert.equal(parseCall(call, false, family === "qwen3" ? "qwen35" : "qwen3"), null);
  }
});

test("JSON and XML changes require exactly the expected numeric arguments", () => {
  const expected = { id: "P02", percent: -20 };
  const change = '<tool_call>{"name":"change","arguments":{"id":"P02","percent":-20}}</tool_call>';
  assert.ok(matches(parseCall(change, false, "qwen3"), "change", expected));
  assert.ok(matches(parseCall("<tool_call><function=change><parameter=id>P02</parameter>"
    + "<parameter=percent>-20</parameter></function></tool_call>", false), "change", expected));
  assert.equal(matches(parseCall(change.replace("-20", '"-20"'), false, "qwen3"), "change", expected), false);
  assert.equal(matches(parseCall(change.replace("-20", '-20,"target":440'), false, "qwen3"), "change", expected), false);
  assert.equal(parseCall("<tool_call>{bad}</tool_call>", false, "qwen3"), null);
  assert.equal(parseCall(change.replace("change", "unknown"), false, "qwen3"), null);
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
