export type MessageRole = "user" | "assistant";

export interface ChatMessage {
  role: MessageRole;
  content: string;
  modelName?: string | null;
}

export interface ChatResponse {
  conversationId: string;
  // The backend returns the assistant's reply text as decision.speech.
  decision: { speech: string };
  telemetry?: { model?: string | null } | null;
}

export interface ChatRequest {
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
