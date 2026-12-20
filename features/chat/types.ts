export type MessageRole = "user" | "assistant";

export interface ProductAction {
  notice?: string | null;
  status: "incomplete" | "preview" | "created" | "cancelled" | "invalid" | "retry";
  draft: {
    id: string;
    name: string | null;
    url: string | null;
    store: string | null;
    targetPrice: number | null;
    currency: string;
    quantity: number | null;
    unit: string;
    unitPrice: number | null;
  } | null;
}

export interface ChatMessage {
  productAction?: ProductAction | null;
  role: MessageRole;
  content: string;
  modelName?: string | null;
}

export interface ChatResponse {
  productAction?: ProductAction | null;
  conversationId: string;
  // The backend returns the assistant's reply text as decision.speech.
  decision: { speech: string };
  telemetry?: { model?: string | null } | null;
}

export interface ChatRequest {
  visibleProductId?: string;
  conversationId: string | null;
  turnId: string;
  message: string;
}

export interface ConversationArchiveItem {
  id: string;
  title: string;
  createdAtUtc: string;
  updatedAtUtc: string;
  messageCount: number;
}

export interface ConversationSnapshot {
  id: string;
  title: string;
  createdAtUtc: string;
  updatedAtUtc: string;
  messages: ChatMessage[];
}
