import { jsonPost, request, requestJson } from "@/lib/http";
import { isDemo } from "@/lib/mode";
import { createSampleConversations, sampleModel } from "./demo";
import type { ChatRequest, ChatResponse, ConversationArchiveItem, ConversationSnapshot } from "./types";

const base = (import.meta.env.VITE_API_BASE_URL ?? "/ai").replace(/\/$/, "");
const archive = `${base}/api/conversations`;
const samples = import.meta.env.MODE === "demo" ? createSampleConversations() : null;
export const initialConversation = samples?.[0] ?? null;

export async function getChatModelName(signal: AbortSignal): Promise<string | null> {
  if (isDemo) return sampleModel;
  const status = await requestJson<{ modelName?: string | null }>(`${base}/health`, { signal, cache: "no-store" });
  return status.modelName ?? null;
}

export async function sendChatRequest(turn: ChatRequest, signal?: AbortSignal): Promise<ChatResponse> {
  if (isDemo) throw new Error("Sample conversations are read-only.");
  return requestJson<ChatResponse>(`${base}/api/chat`, jsonPost(turn, signal));
}

export async function listConversations(signal?: AbortSignal): Promise<ConversationArchiveItem[]> {
  if (samples) {
    return samples.map(({ messages, ...item }) => ({ ...item, messageCount: messages.length }));
  }
  return requestJson<ConversationArchiveItem[]>(archive, { signal });
}

export async function getConversation(id: string, signal?: AbortSignal): Promise<ConversationSnapshot> {
  if (samples) {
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
