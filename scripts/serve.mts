import { randomBytes } from "node:crypto";
import { spawn, type ChildProcess } from "node:child_process";
import { once } from "node:events";
import { resolve } from "node:path";
import { setTimeout as delay } from "node:timers/promises";
import { loadEnv } from "vite";

const preview = process.argv[2] === "preview";
const viteArgs = process.argv.slice(preview ? 3 : 2);
const root = process.cwd();
const priceWatchProject = "backend/Api";
const aiProject = "backend/AiAvatar.Backend";
const aiOrigin = "http://127.0.0.1:5191";
const env = {
  ...loadEnv(preview ? "production" : "development", root, ["PRICEWATCH_", "LLamaSharp__", "ChatModel__"]),
  ...process.env,
};
const backendEnv = { ...env, PRICEWATCH_CHAT_KEY: randomBytes(32).toString("hex") };
const children = new Set<ChildProcess>();
let stopping = false;

function stop(code: number): void {
  if (stopping) return;
  stopping = true;
  process.exitCode = code;
  for (const child of children) child.kill();
}

function start(executable: string, args: string[], cwd = root, childEnv: NodeJS.ProcessEnv = env): ChildProcess {
  const child = spawn(executable, args, { cwd, env: childEnv, stdio: "inherit", windowsHide: true });
  children.add(child);
  child.once("exit", () => children.delete(child));
  child.once("error", (error) => {
    console.error(`Could not start ${executable}: ${error.message}`);
    children.delete(child);
    stop(1);
  });
  return child;
}

function startBackend(name: string, executable: string, args: string[], cwd = root): void {
  const child = start(executable, args, cwd, backendEnv);
  child.once("exit", (code, signal) => {
    if (stopping) return;
    console.error(`${name} exited (${signal ?? code}).`);
    stop(code || 1);
  });
}

async function waitForApi(name: string, url: string): Promise<void> {
  const deadline = Date.now() + 15_000;
  let lastFailure = "No response";
  while (!stopping && Date.now() < deadline) {
    try {
      const response = await fetch(url, { signal: AbortSignal.timeout(500) });
      await response.body?.cancel();
      if (response.ok) return;
      lastFailure = `HTTP ${response.status}`;
    } catch (error) {
      lastFailure = error instanceof Error ? error.message : String(error);
    }
    await delay(150);
  }
  if (!stopping) throw new Error(`${name} did not become ready at ${url}. Last check failed: ${lastFailure}`);
}

process.once("SIGINT", () => stop(130));
process.once("SIGTERM", () => stop(143));

try {
  for (const project of [priceWatchProject, aiProject]) {
    const build = start("dotnet", ["build", project, "-c", "Release", "--nologo"]);
    const [exitCode]: unknown[] = await once(build, "exit");
    if (exitCode !== 0) stop(typeof exitCode === "number" ? exitCode : 1);
    if (stopping) break;
  }

  if (!stopping) {
    startBackend("PriceWatch API", resolve(priceWatchProject, "bin/Release/net11.0/ScheduleManager.exe"), ["serve"]);
    startBackend("AI API", resolve(aiProject, "bin/Release/net11.0/AiAvatar.Backend.exe"), ["--urls", aiOrigin], resolve(aiProject));
    await Promise.all([
      waitForApi("PriceWatch API", "http://127.0.0.1:5057/api/capabilities"),
      waitForApi("AI API", `${aiOrigin}/health`),
    ]);
  }

  if (!stopping) {
    const vite = start(process.execPath,
      ["node_modules/vite/bin/vite.js", ...(preview ? ["preview"] : []), ...viteArgs]);
    vite.once("exit", (code) => stop(code ?? 1));
  }
} catch (error) {
  console.error(error instanceof Error ? error.message : error);
  stop(1);
}
