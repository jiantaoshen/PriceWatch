import { jsonPost, request, requestJson } from "@/lib/http";
import type { Page } from "@/lib/contracts";
import { isDemo } from "@/lib/mode";
import { createSampleConversations, sampleModel } from "./demo";
import type { ChatRequest, ChatResponse, ConversationArchiveItem, ConversationSnapshot } from "./types";

// Use the build-time flag for every branch so demo bundles omit the local API client and its URL.
const base = isDemo ? "" : (import.meta.env.VITE_API_BASE_URL ?? "/ai").replace(/\/$/, "");
const archive = `${base}/api/conversations`;
const samples = isDemo ? createSampleConversations() : [];
export const initialConversation = samples[0] ?? null;

export async function getChatModelName(signal: AbortSignal): Promise<string | null> {
  if (isDemo) return sampleModel;
  const status = await requestJson<{ modelName?: string | null }>(`${base}/health`, { signal, cache: "no-store" });
  return status.modelName ?? null;
}

export async function sendChatRequest(turn: ChatRequest, signal?: AbortSignal): Promise<ChatResponse> {
  if (isDemo) throw new Error("Sample conversations are read-only.");
  return requestJson<ChatResponse>(`${base}/api/chat`, jsonPost(turn, signal));
}

export async function listConversations(page = 1, signal?: AbortSignal): Promise<Page<ConversationArchiveItem>> {
  if (isDemo) {
    const items = page === 1
      ? samples.map(({ messages, ...item }) => ({ ...item, messageCount: messages.length }))
      : [];
    return { page, items, hasNext: false };
  }
  return requestJson<Page<ConversationArchiveItem>>(`${archive}?page=${page}`, { signal });
}

export async function getConversation(id: string, signal?: AbortSignal): Promise<ConversationSnapshot> {
  if (isDemo) {
    const sample = samples.find((item) => item.id === id);
    if (!sample) throw new Error("Sample conversation not found.");
    return sample;
  }
  return requestJson<ConversationSnapshot>(`${archive}/${encodeURIComponent(id)}`, { signal });
}

export async function deleteConversation(id: string, signal?: AbortSignal): Promise<void> {
  if (isDemo) throw new Error("Sample conversations are read-only.");
  await request(`${archive}/${encodeURIComponent(id)}`, { method: "DELETE", signal });
}
