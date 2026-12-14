import type { IncomingMessage, ServerResponse } from "node:http";
import { recentAlerts } from "../logic/alerts.ts";
import { updatePrices } from "../logic/mutations.ts";
import { testNotification } from "../logic/notification-test.ts";
import { products } from "../logic/products.ts";
import { itemDetails, itemHistory, runOverview } from "../logic/queries.ts";
import { changeScheduler, readScheduler, schedulerAvailable } from "../logic/scheduler.ts";

const localAddress = new Set(["127.0.0.1", "::ffff:127.0.0.1", "::1"]);
const localHost = /^(127\.0\.0\.1|localhost)(:\d{1,5})?$/i;

function failure(message: string, status: number): Response {
  return Response.json({ error: message }, { status });
}

async function dispatch(request: Request, url: URL): Promise<Response> {
  const scheduler = schedulerAvailable();
  const route = url.pathname;
  if (request.method === "GET") {
    const { searchParams } = url;
    const page = searchParams.get("page");
    if (route === "/api/capabilities") return Response.json({ scheduler });
    if (route === "/api/products") {
      return Response.json(products(searchParams.get("filter") ?? "active",
        searchParams.get("q") ?? "", searchParams.get("sort") ?? "name", page));
    }
    if (route.startsWith("/api/items/")) {
      const match = /^\/api\/items\/([^/]+)(\/history)?$/.exec(route);
      if (!match) return failure("Item not found.", 404);
      const id = decodeURIComponent(match[1]);
      if (match[2]) {
        const history = itemHistory(id, page);
        return history ? Response.json(history) : failure("Item not found.", 404);
      }
      const details = itemDetails(id);
      return details.item ? Response.json(details) : failure("Item not found.", 404);
    }
    if (route === "/api/runs") return Response.json(runOverview(searchParams.get("id"), page, searchParams.get("resultsPage")));
    if (route === "/api/notifications") return Response.json(recentAlerts(page));
    if (route === "/api/scheduler") {
      return scheduler ? readScheduler() : failure("Windows Task Scheduler is unavailable.", 501);
    }
  }
  if (request.method === "POST") {
    if (route === "/api/scheduler") {
      return scheduler ? changeScheduler(request) : failure("Windows Task Scheduler is unavailable.", 501);
    }
    if (route === "/api/notifications/test") {
      const status = await testNotification();
      return Response.json({ redirect: `/notifications?message=${status}` });
    }
    if (route.startsWith("/api/mutations/")) {
      if (request.headers.get("content-type")?.split(";", 1)[0] !== "application/x-www-form-urlencoded") {
        return failure("Expected form data.", 415);
      }
      const form = await request.formData();
      const redirect = updatePrices(route.slice("/api/mutations/".length), form);
      return redirect ? Response.json({ redirect }) : failure("Unknown operation.", 404);
    }
  }
  return failure("API route not found.", 404);
}

async function respond(req: IncomingMessage): Promise<Response> {
  const host = req.headers.host;
  const forwarded = req.headers["x-forwarded-host"];
  if (!host || !localHost.test(host) || !localAddress.has(req.socket.remoteAddress ?? "")
    || (forwarded !== undefined && forwarded !== host)) {
    return failure("PriceWatch can only be accessed on localhost.", 403);
  }
  const origin = new URL(`http://${host}`).origin;
  const url = new URL(req.url!, origin);
  if (url.origin !== origin || !url.pathname.startsWith("/api/")) {
    return failure("Invalid local API URL.", 400);
  }
  const method = req.method ?? "GET";
  if (method !== "GET" && method !== "POST") return failure("Method not allowed.", 405);
  if (method === "POST") {
    const fetchSite = req.headers["sec-fetch-site"];
    if (req.headers.origin !== origin || (fetchSite && fetchSite !== "same-origin" && fetchSite !== "none")) {
      return failure("Cross-origin operations are blocked.", 403);
    }
  }

  const headers = new Headers();
  for (const [name, value] of Object.entries(req.headers)) {
    if (typeof value === "string") headers.set(name, value);
  }
  if (method === "GET") return dispatch(new Request(url, { headers }), url);
  const limit = url.pathname === "/api/scheduler" ? 2_048 : 32_768;
  if (Number(headers.get("content-length")) > limit) {
    req.resume();
    return failure("Request too large.", 413);
  }
  const chunks: Buffer[] = [];
  let length = 0;
  for await (const chunk of req.iterator({ destroyOnReturn: false }) as AsyncIterable<Buffer>) {
    length += chunk.length;
    if (length > limit) {
      req.resume();
      return failure("Request too large.", 413);
    }
    chunks.push(chunk);
  }
  return dispatch(new Request(url, { method, headers, body: Buffer.concat(chunks).toString("utf8") }), url);
}

export function localApi(req: IncomingMessage, res: ServerResponse, next: () => void) {
  if (!req.url?.startsWith("/api/")) {
    next();
    return;
  }
  void (async () => {
    let response: Response;
    try {
      response = await respond(req);
    } catch (error) {
      const message = error instanceof Error ? error.message : "PriceWatch request failed.";
      const invalid = req.method === "POST" && req.url!.startsWith("/api/mutations/");
      response = failure(message, invalid ? 400 : 500);
    }
    res.statusCode = response.status;
    response.headers.forEach((value, key) => res.setHeader(key, value));
    res.setHeader("Cache-Control", "no-store");
    res.setHeader("X-Content-Type-Options", "nosniff");
    res.end(await response.text());
  })().catch((error: unknown) => res.destroy(error instanceof Error ? error : undefined));
}
