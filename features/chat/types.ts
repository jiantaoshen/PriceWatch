export type MessageRole = "user" | "assistant";
export type ChatMode = "natural" | "fixed";

export interface ProductAction {
  notice?: string | null;
  status: "incomplete" | "preview" | "created" | "cancelled" | "invalid" | "retry"
    | "selecting" | "editing" | "changed" | "deleted" | "unknown" | "results";
  operation?: "create" | "change" | "delete" | "search" | "none";
  selectionId?: string | null;
  selection?: {
    hasNext: boolean;
    items: Array<{
      id: string;
      name: string;
      store: string | null;
      url: string | null;
      currentPrice: number | null;
      targetPrice: number | null;
      currency: string;
      archivedAt: string | null;
    }>;
  } | null;
  original?: { id: string; name: string; store: string | null; archivedAt: string | null } | null;
  draft: {
    id: string;
    name: string | null;
    url: string | null;
    store: string | null;
    targetPrice: number | null;
    currency: string;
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
  content: string;
  telemetry?: { model?: string | null } | null;
}

export interface ChatRequest {
  mode?: ChatMode;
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
