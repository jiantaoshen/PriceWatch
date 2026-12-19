// Text chat and conversation archive requests.
import type {
  ChatRequest,
  ChatResponse,
  ConversationArchiveItem,
  ConversationSnapshot,
} from "@/components/chat/types/chat";

const API_BASE_URL =
  import.meta.env.VITE_API_BASE_URL ?? (import.meta.env.MODE === "demo" ? "http://localhost:5191" : "/ai");

export async function getChatModelName(signal: AbortSignal): Promise<string | null> {
  const response = await fetch(`${API_BASE_URL}/health`, { signal, cache: "no-store" });
  if (!response.ok) return null;

  const status: { modelName?: string | null } = await response.json();
  return status.modelName ?? null;
}

export async function sendChatRequest(
  request: ChatRequest,
  signal?: AbortSignal,
): Promise<ChatResponse> {
  const response = await fetch(`${API_BASE_URL}/api/chat`, {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    body: JSON.stringify(request),
    signal,
  });

  if (!response.ok) {
    const details = await response.text();
    throw new Error(
      extractProblemDetail(details) ?? `Backend returned HTTP ${response.status}.`,
    );
  }

  return (await response.json()) as ChatResponse;
}

export async function listConversations(
  signal?: AbortSignal,
): Promise<ConversationArchiveItem[]> {
  const response = await fetch(`${API_BASE_URL}/api/conversations`, { signal });

  if (!response.ok) {
    const details = await response.text();
    throw new Error(
      extractProblemDetail(details) ?? `Backend returned HTTP ${response.status}.`,
    );
  }

  return (await response.json()) as ConversationArchiveItem[];
}

export async function deleteConversation(
  conversationId: string,
  signal?: AbortSignal,
): Promise<void> {
  const response = await fetch(
    `${API_BASE_URL}/api/conversations/${encodeURIComponent(conversationId)}`,
    { method: "DELETE", signal },
  );

  if (!response.ok) {
    const details = await response.text();
    throw new Error(
      extractProblemDetail(details) ?? `Backend returned HTTP ${response.status}.`,
    );
  }
}

export async function getConversation(
  conversationId: string,
  signal?: AbortSignal,
): Promise<ConversationSnapshot> {
  const response = await fetch(
    `${API_BASE_URL}/api/conversations/${encodeURIComponent(conversationId)}`,
    { signal },
  );

  if (!response.ok) {
    const details = await response.text();
    throw new Error(
      extractProblemDetail(details) ?? `Backend returned HTTP ${response.status}.`,
    );
  }

  return (await response.json()) as ConversationSnapshot;
}

function extractProblemDetail(raw: string): string | null {
  try {
    const parsed = JSON.parse(raw) as { detail?: string; error?: string };
    return parsed.detail ?? parsed.error ?? null;
  } catch {
    return raw.trim() || null;
  }
}
