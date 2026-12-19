import { useEffect, useState, useSyncExternalStore } from "react";
import { isDemo } from "./mode";

let revision = 0;
const listeners = new Set<() => void>();

function subscribe(listener: () => void) {
  if (!isDemo) return () => {};
  listeners.add(listener);
  return () => { listeners.delete(listener); };
}

function getRevision() {
  return revision;
}

export async function api<T>(url: string, options?: RequestInit): Promise<T> {
  if (import.meta.env.MODE === "demo") {
    const { demoRequest } = await import("./demo/api");
    options?.signal?.throwIfAborted();
    const result = demoRequest(url, options);
    if (options?.method === "POST") {
      revision++;
      listeners.forEach((listener) => listener());
    }
    return result as T;
  }

  const response = await fetch(url, options);
  if (!response.headers.get("content-type")?.startsWith("application/json")) {
    throw new Error("PriceWatch local API is unavailable.");
  }
  const data = await response.json();
  if (!response.ok) throw new Error(data.error || `Request failed (${response.status}).`);
  return data as T;
}

export function useApi<T>(url: string) {
  const version = useSyncExternalStore(subscribe, getRevision);
  const [result, setResult] = useState<{ url: string; version: number; data?: T; error?: string }>();
  useEffect(() => {
    const request = new AbortController();
    void api<T>(url, { signal: request.signal }).then(
      (data) => { if (!request.signal.aborted) setResult({ url, version, data }); },
      (error: unknown) => {
        if (!request.signal.aborted) {
          setResult({ url, version, error: error instanceof Error ? error.message : "PriceWatch request failed." });
        }
      },
    );
    return () => request.abort();
  }, [url, version]);
  return result?.url === url && result.version === version ? result : undefined;
}
