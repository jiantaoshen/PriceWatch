import { spawn } from "node:child_process";
import { once } from "node:events";
import { createInterface } from "node:readline";
import { fileURLToPath } from "node:url";

export type Completion = {
  content: string;
  stopType: string;
  milliseconds: number;
  firstTextMs?: number | null;
  generated?: number;
};

type Worker = {
  architecture: string;
  switchable: boolean;
  prefill: (prefix: string) => Promise<number>;
  complete: (prompt: string, limit: number) => Promise<Completion>;
};

const project = fileURLToPath(new URL("../backend/Qwen.Eval/", import.meta.url));

export async function runLLamaSharp(model: string, evaluate: (worker: Worker) => Promise<void>): Promise<void> {
  const build = spawn("dotnet", ["build", "-c", "Release", "--nologo", "-v:q"], {
    cwd: project, windowsHide: true, stdio: "inherit",
  });
  const [buildCode] = await once(build, "close");
  if (buildCode !== 0) throw new Error("Could not build the LLamaSharp eval worker.");
  const child = spawn("dotnet", ["bin/Release/net11.0/Qwen.Eval.dll", model], {
    cwd: project, windowsHide: true, stdio: ["pipe", "pipe", "pipe"],
  });
  const closed = once(child, "close");
  const lines = createInterface({ input: child.stdout })[Symbol.asyncIterator]();
  let logTail = "";
  child.stderr.setEncoding("utf8").on("data", (chunk: string) => {
    logTail = (logTail + chunk).slice(-2000);
  });
  const abort = (): void => { child.kill(); };
  process.once("SIGINT", abort);
  process.once("SIGTERM", abort);
  async function read(): Promise<Record<string, unknown>> {
    const line = await lines.next();
    if (line.done) {
      await closed;
      throw new Error(`LLamaSharp stopped before replying. ${logTail.trim()}`);
    }
    const data: unknown = JSON.parse(line.value);
    if (typeof data !== "object" || data === null) throw new Error("Invalid LLamaSharp response.");
    return data as Record<string, unknown>;
  }
  try {
    const { architecture, switchable } = await read();
    if (typeof architecture !== "string" || typeof switchable !== "boolean") {
      throw new Error("Invalid GGUF metadata.");
    }
    await evaluate({
      architecture, switchable,
      async prefill(prefix) {
        child.stdin.write(JSON.stringify(prefix) + "\n");
        const { prefixTokens } = await read();
        if (typeof prefixTokens !== "number") throw new Error("Missing prefix token count.");
        return prefixTokens;
      },
      async complete(prompt, limit) {
        child.stdin.write(JSON.stringify({ prompt, limit }) + "\n");
        const { content, stopType, milliseconds, generated, firstTextMs } = await read();
        if (typeof content !== "string" || typeof stopType !== "string" || typeof milliseconds !== "number"
          || typeof generated !== "number" || (firstTextMs !== null && typeof firstTextMs !== "number")) {
          throw new Error("Invalid LLamaSharp completion.");
        }
        return { content, stopType, milliseconds, generated, firstTextMs };
      },
    });
    child.stdin.end();
    const [code] = await closed;
    if (code !== 0) throw new Error(`LLamaSharp exited with code ${code}. ${logTail.trim()}`);
  } finally {
    process.off("SIGINT", abort);
    process.off("SIGTERM", abort);
    if (child.exitCode === null && child.signalCode === null) child.kill();
    await closed;
  }
}
