import { spawn } from "node:child_process";
import { resolve } from "node:path";
import { setTimeout as delay } from "node:timers/promises";
import { loadEnv } from "vite";

const preview = process.argv[2] === "preview";
const viteArgs = process.argv.slice(preview ? 3 : 2);
const root = process.cwd();
const env = { ...loadEnv(preview ? "production" : "development", root, "PRICEWATCH_"), ...process.env };
const options = { cwd: root, env, stdio: "inherit", windowsHide: true };
const children = new Set();
let stopping = false;

function stop(code) {
  if (stopping) return;
  stopping = true;
  process.exitCode = code;
  for (const child of children) child.kill();
}

function start(executable, args) {
  const child = spawn(executable, args, options);
  children.add(child);
  child.once("exit", () => children.delete(child));
  child.once("error", (error) => {
    console.error(error.message);
    children.delete(child);
    stop(1);
  });
  return child;
}

process.once("SIGINT", () => stop(130));
process.once("SIGTERM", () => stop(143));

try {
  const build = start("dotnet", ["build", "backend/Api", "-c", "Release", "--nologo"]);
  const exitCode = await new Promise((done) => {
    build.once("exit", done);
    build.once("error", () => done(1));
  });
  if (exitCode !== 0) stop(exitCode ?? 1);

  if (!stopping) {
    const backend = start(resolve("backend/Api/bin/Release/net10.0/ScheduleManager.exe"), ["serve"]);
    backend.once("exit", (code) => stop(code || 1));
    const deadline = Date.now() + 15_000;
    let ready = false;
    while (!stopping && Date.now() < deadline) {
      try {
        const response = await fetch("http://127.0.0.1:5057/api/capabilities", { signal: AbortSignal.timeout(500) });
        await response.body?.cancel();
        if (response.ok) {
          ready = true;
          break;
        }
      } catch {
        // The API may still be starting.
      }
      await delay(150);
    }
    if (!stopping && !ready) throw new Error("PriceWatch API did not become ready on 127.0.0.1:5057.");
    if (!stopping) {
      const vite = start(process.execPath,
        ["node_modules/vite/bin/vite.js", ...(preview ? ["preview"] : []), ...viteArgs]);
      vite.once("exit", (code) => stop(code ?? 1));
    }
  }
} catch (error) {
  console.error(error instanceof Error ? error.message : error);
  stop(1);
}
