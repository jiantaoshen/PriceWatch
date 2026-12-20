function isJson(response: Response) {
  const type = response.headers.get("content-type")?.split(";")[0].trim().toLowerCase();
  return type === "application/json" || type?.endsWith("+json");
}

async function errorMessage(response: Response) {
  const fallback = `Request failed (HTTP ${response.status}).`;
  if (!isJson(response)) {
    return response.headers.get("content-type")?.startsWith("text/plain")
      ? (await response.text()).trim() || fallback
      : fallback;
  }

  const body = await response.json().catch(() => null);
  for (const message of [body?.detail, body?.error, body?.title]) {
    if (typeof message === "string" && message.trim()) return message;
  }
  return fallback;
}

export async function request(url: string, options?: RequestInit): Promise<Response> {
  const response = await fetch(url, options);
  if (!response.ok) throw new Error(await errorMessage(response));
  return response;
}

export async function requestJson<T>(url: string, options?: RequestInit): Promise<T> {
  const response = await request(url, options);
  if (!isJson(response)) throw new Error("The API did not return JSON. Check that the local service is running.");
  return response.json();
}

export function jsonPost<T>(body: T, signal?: AbortSignal): RequestInit {
  return {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
    signal,
  };
}
