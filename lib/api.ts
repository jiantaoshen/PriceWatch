import { useEffect, useState } from "react";

export async function api<T>(url: string, options?: RequestInit): Promise<T> {
  const response = await fetch(url, options);
  if (!response.headers.get("content-type")?.startsWith("application/json")) {
    throw new Error("PriceWatch local API is unavailable.");
  }
  const data = await response.json();
  if (!response.ok) throw new Error(data.error || `Request failed (${response.status}).`);
  return data as T;
}

export function useApi<T>(url: string) {
  const [result, setResult] = useState<{ url: string; data?: T; error?: string }>();
  useEffect(() => {
    const request = new AbortController();
    void api<T>(url, { signal: request.signal }).then(
      (data) => { if (!request.signal.aborted) setResult({ url, data }); },
      (error: unknown) => {
        if (!request.signal.aborted) {
          setResult({ url, error: error instanceof Error ? error.message : "PriceWatch request failed." });
        }
      },
    );
    return () => request.abort();
  }, [url]);
  return result?.url === url ? result : undefined;
}
