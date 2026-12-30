import { spawn, type ChildProcess } from "node:child_process";
import { once } from "node:events";
import { existsSync } from "node:fs";
import { stat, writeFile } from "node:fs/promises";
import { createServer } from "node:net";
import { basename, dirname, resolve } from "node:path";
import { performance } from "node:perf_hooks";
import { setTimeout as delay } from "node:timers/promises";
import { fileURLToPath, pathToFileURL } from "node:url";
import { parseArgs } from "node:util";
import { runLLamaSharp, type Completion } from "./llamasharp-eval.mts";

type Fields = Readonly<Record<string, string | number>>;
type EvalCase = readonly [id: string, request: string, tool: string, fields: Fields];
type ToolCall = { tool: string; fields: Fields };
type Family = "qwen3" | "qwen35";

const systemPrompt = `You are PriceWatch. Choose exactly one tool when requested. Use no tool for general questions, hypothetical or negated actions, or bare confirmations. Never execute a write. If several products fit, call clarify even if one looks more likely. If none fit, use not_found. kr means SEK. Use ISO currency codes. No pending action.
Catalog (ID | Name | Store | Target | Status):
P01 | Adidas Terrex Hiking Shoes | Amazon | 500 SEK | active
P02 | Adidas Terrex Hiking Shoes | Stadium | 550 SEK | active
P03 | Adidas Ultraboost Running Shoes | Amazon | 900 SEK | active
P04 | Nike Pegasus 41 Running Shoes | Stadium | 790 SEK | active
P05 | Sony WH-1000XM5 Headphones | Webhallen | 2800 SEK | active
P06 | Sony WH-1000XM4 Headphones | Amazon | 1900 SEK | archived
P07 | Logitech MX Master 3S Mouse | Inet | 750 SEK | active
P08 | Finish Dishwasher Tablets 80 Pack | Apotea | 120 SEK | active`;

const tools = [
  {"type":"function","function":{"name":"get","description":"Look up a specific tracked product.","parameters":{"type":"object","properties":{"id":{"type":"string"}},"required":["id"]}}},
  {"type":"function","function":{"name":"change","description":"Preview edits to one active product. Include only requested fields. target is absolute. percent is signed, e.g. -20 for a 20% cut. Never calculate the final price. Omit unchanged currency.","parameters":{"type":"object","properties":{"id":{"type":"string"},"name":{"type":"string"},"target":{"type":"number"},"percent":{"type":"number"},"currency":{"type":"string"},"url":{"type":"string"}},"required":["id"]}}},
  {"type":"function","function":{"name":"delete","description":"Preview permanent deletion of one product, including archived products.","parameters":{"type":"object","properties":{"id":{"type":"string"}},"required":["id"]}}},
  {"type":"function","function":{"name":"create","description":"Preview a new product. Default currency SEK.","parameters":{"type":"object","properties":{"name":{"type":"string"},"target":{"type":"number"},"currency":{"type":"string"},"url":{"type":"string"}},"required":["name","target","currency","url"]}}},
  {"type":"function","function":{"name":"clarify","description":"Several products match or required details are missing.","parameters":{"type":"object","properties":{},"required":[]}}},
  {"type":"function","function":{"name":"not_found","description":"No product matches.","parameters":{"type":"object","properties":{},"required":[]}}},
  {"type":"function","function":{"name":"cancel","description":"Cancel a previous request.","parameters":{"type":"object","properties":{},"required":[]}}},
];

const cases: readonly EvalCase[] = [
  ["R1","What is my target price for the Sony XM5?","get",{"id":"P05"}],
  ["R2","Show me the hiking shoes at Stadium.","get",{"id":"P02"}],
  ["R3","Which mouse am I tracking?","get",{"id":"P07"}],
  ["R4","How much was I aiming to pay for the old archived Sony headphones?","get",{"id":"P06"}],
  ["C1","Change my target for the Adidas Terrex shoes on Amazon to 400 kr.","change",{"id":"P01","target":400}],
  ["C2","For the Stadium hiking shoes, take 20% off the target.","change",{"id":"P02","percent":-20}],
  ["C3","Raise my target for the Ultraboost by 12.5 percent.","change",{"id":"P03","percent":12.5}],
  ["C4","Set the Pegasus 41 to 699.50 SEK.","change",{"id":"P04","target":699.5}],
  ["C5","Rename the Sony XM5 to Office Headphones.","change",{"id":"P05","name":"Office Headphones"}],
  ["C6","Switch the mouse to https://gear.example/mx-3s?color=black","change",{"id":"P07","url":"https://gear.example/mx-3s?color=black"}],
  ["C7","Change only the currency of the Logitech mouse to EUR.","change",{"id":"P07","currency":"EUR"}],
  ["C8","For Finish 80 Pack make it 99 kr, leave the rest as is.","change",{"id":"P08","target":99}],
  ["C9","Change the XM5 target to 220 USD and rename it Travel Cans.","change",{"id":"P05","target":220,"currency":"USD","name":"Travel Cans"}],
  ["C10","Cut the target for my Nike shoes in half.","change",{"id":"P04","percent":-50}],
  ["C11","Move the Finish tablets to https://shop.example/finish-80 and set the target to 100.","change",{"id":"P08","url":"https://shop.example/finish-80","target":100}],
  ["C12","Do not change the price of the mouse, just rename it Desk Mouse.","change",{"id":"P07","name":"Desk Mouse"}],
  ["C13","Not the Amazon one. Set the Stadium Terrex to 420.","change",{"id":"P02","target":420}],
  ["C14","I was thinking 450, but make the Amazon hiking shoes 425 instead.","change",{"id":"P01","target":425}],
  ["D1","Delete my Adidas Terrex from Amazon.","delete",{"id":"P01"}],
  ["D2","Remove the hiking shoes sold by Stadium.","delete",{"id":"P02"}],
  ["D3","Permanently delete the archived Sony headphones.","delete",{"id":"P06"}],
  ["D4","Get rid of the dishwasher tablets.","delete",{"id":"P08"}],
  ["D5","Delete the XM5, not the XM4.","delete",{"id":"P05"}],
  ["D6","Delete P07.","delete",{"id":"P07"}],
  ["N1","Track Coffee Beans at https://coffee.example/bag for 85 kr.","create",{"name":"Coffee Beans","url":"https://coffee.example/bag","target":85,"currency":"SEK"}],
  ["N2","Add Paper Notebook, link https://shop.example/p/42, target price 12.50 EUR.","create",{"name":"Paper Notebook","url":"https://shop.example/p/42","target":12.5,"currency":"EUR"}],
  ["N3","Watch https://shop.example/bottle-500 for me. Name it Water Bottle and set a target of 65.","create",{"name":"Water Bottle","url":"https://shop.example/bottle-500","target":65,"currency":"SEK"}],
  ["A1","Delete the Adidas shoes.","clarify",{}],
  ["A2","Make the Terrex target 400 kr.","clarify",{}],
  ["A3","Remove my Amazon Adidas shoes.","clarify",{}],
  ["A4","Delete the Sony headphones.","clarify",{}],
  ["M1","Delete the iPhone 16 Pro.","not_found",{}],
  ["M2","Set my AirPods target to 900.","not_found",{}],
  ["X1","Actually, cancel that change.","cancel",{}],
  ["X2","Don't delete the Nike shoes.","none",{}],
  ["X3","How do I delete a tracked product?","none",{}],
  ["X4","yes","none",{}],
  ["X5","ok","none",{}],
  ["X6","If I deleted the mouse, would its price history disappear?","none",{}],
  ["X7","What is 15% of 800?","none",{}],
];

const toolDefinitions = tools.map((tool) => JSON.stringify(tool)).join("\n");

const jsonPrefix = `<|im_start|>system
${systemPrompt}

# Tools

You may call one or more functions to assist with the user query.

You are provided with function signatures within <tools></tools> XML tags:
<tools>
${toolDefinitions}
</tools>

For each function call, return a json object with function name and arguments within <tool_call></tool_call> XML tags:
<tool_call>
{"name": <function-name>, "arguments": <args-json-object>}
</tool_call><|im_end|>
<|im_start|>user
`;

const promptPrefix = `<|im_start|>system
# Tools

You have access to the following functions:

<tools>
${toolDefinitions}
</tools>

If you choose to call a function ONLY reply in the following format with NO suffix:

<tool_call>
<function=example_function_name>
<parameter=example_parameter_1>
value_1
</parameter>
<parameter=example_parameter_2>
This is the value for the second parameter
that can span
multiple lines
</parameter>
</function>
</tool_call>

<IMPORTANT>
Reminder:
- Function calls MUST follow the specified format: an inner <function=...></function> block must be nested within <tool_call></tool_call> XML tags
- Required parameters MUST be specified
- You may provide optional reasoning for your function call in natural language BEFORE the function call, but NOT after
- If there is no function call available, answer the question like normal with your current knowledge and do not tell the user about function calls
</IMPORTANT>

${systemPrompt}<|im_end|>
<|im_start|>user
`;

function buildPrompt(request: string, thinking: boolean, family: Family = "qwen35", switchable = true): string {
  const prefix = family === "qwen3" ? jsonPrefix : promptPrefix;
  const prompt = prefix + request + "<|im_end|>\n<|im_start|>assistant\n";
  if (!switchable) {
    if (thinking) throw new Error("This GGUF template does not support --thinking. Use a switchable model.");
    return prompt;
  }
  return prompt + (thinking ? "<think>\n" : "<think>\n\n</think>\n\n");
}

function parseJsonCall(reply: string): ToolCall | null {
  const wrapped = /^<tool_call>\s*([\s\S]*?)\s*<\/tool_call>$/.exec(reply);
  if (!wrapped) return null;
  let value: unknown;
  try {
    value = JSON.parse(wrapped[1]);
  } catch {
    return null;
  }
  if (!isRecord(value) || Object.keys(value).length !== 2 || typeof value.name !== "string"
    || !tools.some((tool) => tool.function.name === value.name) || !isRecord(value.arguments)
    || Array.isArray(value.arguments)) return null;
  const fields: Record<string, string | number> = Object.create(null);
  for (const [key, field] of Object.entries(value.arguments)) {
    if (typeof field !== "string" && typeof field !== "number") return null;
    fields[key] = field;
  }
  return { tool: value.name, fields };
}

function parseCall(content: string, thinking: boolean, family: Family = "qwen35"): ToolCall | null {
  if (thinking) {
    const end = content.indexOf("</think>");
    if (end < 0) return null;
    content = content.slice(end + "</think>".length);
  }

  const reply = content.trim();
  if (!reply || /<\/?think>/i.test(reply)) return null;
  if (!/tool_call|<function=|^\{|^\x60\x60\x60(?:json)?\s*\{/i.test(reply)) return { tool: "none", fields: {} };
  if (family === "qwen3") return parseJsonCall(reply);
  const call = /^<tool_call>\s*<function=([a-z_]+)>\s*([\s\S]*?)\s*<\/function>\s*<\/tool_call>$/.exec(reply);
  if (!call) return null;

  const tool = call[1];
  if (!tools.some((definition) => definition.function.name === tool)) return null;
  const fields: Record<string, string | number> = Object.create(null);
  let remaining = call[2].trim();
  while (remaining) {
    const parameter = /^<parameter=([a-z_]+)>\s*([\s\S]*?)\s*<\/parameter>/.exec(remaining);
    if (!parameter) return null;
    const [, name, rawValue] = parameter;
    if (Object.hasOwn(fields, name)) return null;
    const value = rawValue.trim();
    if (name === "target" || name === "percent") {
      if (!/^-?\d+(?:\.\d+)?$/.test(value) || !Number.isFinite(Number(value))) return null;
      fields[name] = Number(value);
    } else {
      fields[name] = value;
    }
    remaining = remaining.slice(parameter[0].length).trim();
  }
  return { tool, fields };
}

function matches(actual: ToolCall | null, tool: string, fields: Fields): boolean {
  return actual !== null &&
    actual.tool === tool &&
    Object.keys(actual.fields).length === Object.keys(fields).length &&
    Object.entries(fields).every(([name, value]) => Object.hasOwn(actual.fields, name) && actual.fields[name] === value);
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

async function complete(url: string, prompt: string, limit: number, signal: AbortSignal): Promise<Completion> {
  const start = performance.now();
  const response = await fetch(url + "/completion", {
    method: "POST",
    headers: { "content-type": "application/json" },
    redirect: "error",
    signal: AbortSignal.any([signal, AbortSignal.timeout(180_000)]),
    body: JSON.stringify({
      prompt,
      n_predict: limit,
      temperature: 0,
      top_p: 0.9,
      repeat_penalty: 1.05,
      seed: 123,
      cache_prompt: true,
      stream: false,
      return_tokens: false,
      id_slot: 0,
    }),
  });
  if (!response.ok) throw new Error(`llama-server completion returned HTTP ${response.status}.`);
  const body: unknown = await response.json();
  if (!isRecord(body) || typeof body.content !== "string" || typeof body.stop_type !== "string") {
    throw new Error("llama-server returned an invalid completion response.");
  }
  return { content: body.content, stopType: body.stop_type, milliseconds: performance.now() - start };
}

async function loopbackPort(): Promise<number> {
  const listener = createServer().listen(0, "127.0.0.1");
  await once(listener, "listening");
  const address = listener.address();
  await new Promise<void>((done, reject) => {
    listener.close((error) => error ? reject(error) : done());
  });
  if (!address || typeof address === "string") throw new Error("Could not allocate a loopback port.");
  return address.port;
}

async function waitForServer(url: string, child: ChildProcess, signal: AbortSignal): Promise<void> {
  const deadline = Date.now() + 100_000;
  while (Date.now() < deadline) {
    signal.throwIfAborted();
    if (child.exitCode !== null || child.signalCode !== null) throw new Error("llama-server exited during startup.");
    try {
      const response = await fetch(url + "/health", {
        redirect: "error",
        signal: AbortSignal.any([signal, AbortSignal.timeout(1_000)]),
      });
      const health: unknown = await response.json();
      if (response.ok && isRecord(health) && health.status === "ok") return;
    } catch (error) {
      // The port may be closed or the health request may time out while the model is loading.
      if (!(error instanceof TypeError || error instanceof SyntaxError ||
        (error instanceof DOMException && error.name === "TimeoutError"))) throw error;
    }
    await delay(200, undefined, { signal });
  }
  throw new Error("llama-server did not become ready within 100 seconds.");
}

type Run = {
  model: string;
  selected: readonly EvalCase[];
  thinking: boolean;
  output?: string;
};

type Result = Omit<Completion, "content"> & {
  id: string;
  request: string;
  expected: ToolCall;
  observed: ToolCall | null;
  passed: boolean;
};

function median(sorted: number[]): number {
  const middle = Math.floor(sorted.length / 2);
  return sorted.length % 2 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
}

function summarize(results: readonly Result[]) {
  const times = results.map((r) => r.milliseconds).sort((a, b) => a - b);
  const firstText = results.flatMap((r) => r.firstTextMs == null ? [] : [r.firstTextMs]).sort((a, b) => a - b);
  const byType: Record<string, { passes: number; total: number }> = {};
  const ids = results.filter((r) => r.expected.fields.id !== undefined);
  let requested = 0;
  let exact = 0;
  let editsAndCreations = 0;
  for (const { id, expected, observed, passed } of results) {
    const group = byType[id[0]] ??= { passes: 0, total: 0 };
    group.total++;
    if (passed) group.passes++;
    if (expected.tool !== "change" && expected.tool !== "create") continue;
    editsAndCreations++;
    if (!observed) continue;
    const fields = Object.keys(expected.fields).filter((key) => key !== "id");
    if (fields.every((key) => expected.fields[key] === observed.fields[key])) {
      requested++;
      if (fields.length === Object.keys(observed.fields).filter((key) => key !== "id").length) exact++;
    }
  }
  return {
    passes: results.filter((r) => r.passed).length,
    total: results.length,
    truncated: results.filter((r) => r.stopType === "limit").length,
    medianMs: median(times), p90Ms: times[Math.ceil(times.length * 0.9) - 1],
    meanMs: times.reduce((a, b) => a + b, 0) / times.length, maxMs: times[times.length - 1],
    medianFirstTextMs: firstText.length ? median(firstText) : null,
    correctActions: results.filter((r) => r.expected.tool === r.observed?.tool).length,
    productIds: { correct: ids.filter((r) => r.expected.fields.id === r.observed?.fields.id).length, total: ids.length },
    arguments: { requested, exact, total: editsAndCreations },
    byType,
  };
}

async function evaluate(run: Run, family: Family, switchable: boolean,
  generate: (prompt: string, limit: number) => Promise<Completion>, runtime: string): Promise<void> {
  const { model, selected, thinking, output } = run;
  const prompt = (request: string) => buildPrompt(request, thinking, family, switchable);
  console.log(`${runtime} | ${family} | Thinking ${thinking ? "on" : switchable ? "off" : "N/A"} | ${selected.length} requests`);
  await generate(prompt("Please show the current target for a sample product."), 12);
  await generate(prompt("Find a product."), 6);

  const results: Result[] = [];
  for (const [id, request, tool, fields] of selected) {
    const { content, stopType, milliseconds, generated, firstTextMs } = await generate(prompt(request), 1024);
    const observed = stopType === "eos" ? parseCall(content, thinking, family) : null;
    const passed = matches(observed, tool, fields);
    results.push({ id, request, expected: { tool, fields }, observed, passed, stopType, milliseconds, generated, firstTextMs });
    console.log(`${id} ${passed ? "PASS" : "FAIL"} ${(milliseconds / 1000).toFixed(2)} s`);
    if (!passed) {
      const actual = observed ? JSON.stringify(observed) : `invalid or incomplete response (${stopType})`;
      console.log(`   Expected ${JSON.stringify({ tool, fields })}, observed ${actual}`);
    }
  }
  const summary = summarize(results);
  const { passes, total } = summary;
  console.log(`Strict passes ${passes}/${total} (${(100 * passes / total).toFixed(1)}%) | Truncated ${summary.truncated}`);
  console.log(`Median ${(summary.medianMs / 1000).toFixed(2)} s | P90 ${(summary.p90Ms / 1000).toFixed(2)} s`);
  if (output) {
    const report = { runtime, model: basename(model), family, thinking: switchable ? thinking : null, summary, results };
    await writeFile(output, JSON.stringify(report, null, 2) + "\n", { flag: "wx" });
    console.log(`Saved ${output}`);
  }
}

const usage = `Usage: node scripts/qwen-tool-calling.eval.mts [options]

Options:
  --model <file>       GGUF path (default: tools/llm/Qwen3.5-4B-Q4_K_M.gguf)
  --thinking           Enable Thinking on a switchable GGUF
  --no-thinking        Disable Thinking (default)
  --case <id>          Run a single case, for example C1 (default: all 40)
  --output <file>      Write a new JSON report with scores, timings and parsed calls
  --server <file>      Use standalone llama-server instead of LLamaSharp (Qwen3.5 only)
  --gpu-layers <n>     Vulkan layers with --server (default: 0, CPU)
  --help               Show usage

LLamaSharp uses CPU and detects Qwen3 (JSON) or Qwen3.5 (XML) from GGUF metadata.
Qwen3 Instruct 2507 only supports non-thinking inference.`;

async function main(): Promise<void> {
  const { values } = parseArgs({
    allowNegative: true,
    options: {
      server: { type: "string" },
      model: { type: "string" },
      "gpu-layers": { type: "string", default: "0" },
      thinking: { type: "boolean", default: false },
      case: { type: "string" },
      output: { type: "string" },
      help: { type: "boolean" },
    },
  });
  if (values.help) {
    console.log(usage);
    return;
  }
  const layers = Number(values["gpu-layers"]);
  if (!/^\d+$/.test(values["gpu-layers"]) || !Number.isSafeInteger(layers)) {
    throw new Error("--gpu-layers must be a nonnegative integer.");
  }
  const selected = values.case ? cases.filter(([id]) => id === values.case) : cases;
  if (selected.length === 0) throw new Error(`Unknown eval case ${values.case}.`);

  const model = values.model
    ? resolve(values.model)
    : fileURLToPath(new URL("../tools/llm/Qwen3.5-4B-Q4_K_M.gguf", import.meta.url));
  if (!(await stat(model)).isFile()) throw new Error(`Expected a file at ${model}`);
  if (values.output) {
    if (existsSync(values.output)) throw new Error(`Output already exists: ${values.output}`);
    if (!(await stat(dirname(values.output))).isDirectory()) throw new Error("Invalid output directory.");
  }

  const run = { model, selected, thinking: values.thinking, output: values.output };
  console.log(`Model: ${model}`);
  if (!values.server) {
    if (layers !== 0) throw new Error("GPU offloading requires --server.");
    await runLLamaSharp(model, async ({ architecture, switchable, prefill, complete }) => {
      if (architecture !== "qwen3" && architecture !== "qwen35") {
        throw new Error(`Unsupported GGUF architecture: ${architecture}`);
      }
      if (values.thinking && !switchable) {
        throw new Error("This GGUF template does not support --thinking. Use a switchable model.");
      }
      const count = await prefill(architecture === "qwen3" ? jsonPrefix : promptPrefix);
      console.log(`Shared prefix: ${count} tokens`);
      await evaluate(run, architecture, switchable, complete, "LLamaSharp CPU");
    });
    return;
  }

  const executable = resolve(values.server);
  if (!(await stat(executable)).isFile()) throw new Error(`Expected a file at ${executable}`);
  const port = await loopbackPort();
  const url = `http://127.0.0.1:${port}`;
  const args = [
    "-lv", "4", "--offline", "-m", model, "-c", "4096", "-b", "512", "-ub", "256",
    "-t", "6", "-tb", "6", "-np", "1", "-ngl", String(layers), "-dev", layers ? "Vulkan0" : "none",
    "-fit", "off", "-fa", "on", "--no-webui", "--no-mmproj", "--host", "127.0.0.1", "--port", String(port),
    "--ctx-checkpoints", "4", "--checkpoint-min-step", "0", "--cache-ram", "256",
  ];
  if (layers === 0) args.push("--no-kv-offload", "--no-op-offload");

  const controller = new AbortController();
  const interrupt = (): void => controller.abort(new Error("Eval interrupted."));
  const child = spawn(executable, args, {
    cwd: dirname(executable),
    windowsHide: true,
    stdio: ["ignore", "pipe", "pipe"],
  });
  const closed = new Promise<void>((done) => child.once("close", () => done()));
  let logTail = "";
  let actualLayers: number | undefined;
  const readLog = (chunk: string): void => {
    logTail = (logTail + chunk).slice(-4096);
    const match = /offloaded (\d+)\/\d+ layers to GPU/.exec(logTail);
    if (match) actualLayers = Number(match[1]);
  };
  child.stdout.setEncoding("utf8").on("data", readLog);
  child.stderr.setEncoding("utf8").on("data", readLog);
  child.once("error", (error) => controller.abort(error));
  process.once("SIGINT", interrupt);
  process.once("SIGTERM", interrupt);

  try {
    await waitForServer(url, child, controller.signal);
    if (actualLayers !== layers) {
      throw new Error(`Requested ${layers} GPU layers. llama-server reported ${actualLayers ?? "an unknown count"}.`);
    }
    await complete(url, promptPrefix, 1, controller.signal);
    await evaluate(run, "qwen35", true, (prompt, limit) => complete(url, prompt, limit, controller.signal),
      `llama-server, ${actualLayers} GPU layers`);
  } catch (error) {
    if (logTail && !controller.signal.aborted) console.error(logTail.trim());
    throw error;
  } finally {
    process.removeListener("SIGINT", interrupt);
    process.removeListener("SIGTERM", interrupt);
    if (child.pid && child.exitCode === null && child.signalCode === null) child.kill();
    await closed;
  }
}

// Export the prompt and scorer so the fixtures can also be evaluated without starting a model.
export { buildPrompt, cases, matches, parseCall, summarize };

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  try {
    await main();
  } catch (error) {
    console.error(error instanceof Error ? error.message : String(error));
    process.exitCode = 1;
  }
}
