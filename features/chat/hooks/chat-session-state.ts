import type { ChatMessage, ChatResponse, ConversationSnapshot } from "@/features/chat/types";

export interface ChatSessionState {
  messages: ChatMessage[];
  conversationId: string | null;
  input: string;
  chatState: "idle" | "thinking" | "error";
  error: string | null;
  isConversationLoading: boolean;
  archiveRevision: number;
}

export type ChatSessionAction =
  | { type: "inputChanged"; value: string }
  | { type: "sendStarted"; userMessage: ChatMessage }
  | { type: "sendSucceeded"; response: ChatResponse }
  | { type: "sendFailed"; message: string; retryMessage: string }
  | { type: "conversationLoadStarted" }
  | { type: "conversationLoaded"; conversationId: string; messages: ChatMessage[] }
  | { type: "conversationLoadFailed"; message: string }
  | { type: "reset" };

export function createInitialChatSessionState(conversation?: ConversationSnapshot | null): ChatSessionState {
  return {
    messages: conversation?.messages ?? [],
    conversationId: conversation?.id ?? null,
    input: "",
    chatState: "idle",
    error: null,
    isConversationLoading: false,
    archiveRevision: 0,
  };
}

export function chatSessionReducer(
  state: ChatSessionState,
  action: ChatSessionAction,
): ChatSessionState {
  switch (action.type) {
    case "inputChanged":
      return { ...state, input: action.value };

    case "sendStarted":
      return {
        ...state,
        messages: [...state.messages, action.userMessage],
        input: "",
        error: null,
        chatState: "thinking",
      };

    case "sendSucceeded": {
      const reply: ChatMessage = {
        role: "assistant",
        content: action.response.content,
        ...(action.response.productAction && { productAction: action.response.productAction }),
      };
      return {
        ...state,
        conversationId: action.response.conversationId,
        messages: [...state.messages, reply],
        chatState: "idle",
        archiveRevision: state.archiveRevision + 1,
      };
    }

    case "sendFailed":
      return {
        ...state,
        // Single-flight transport keeps the optimistic user message last.
        messages: state.messages.slice(0, -1),
        // A second message may already be in progress while the first is in flight.
        input: state.input || action.retryMessage,
        error: action.message,
        chatState: "error",
      };

    case "conversationLoadStarted":
      return {
        ...state,
        input: "",
        error: null,
        chatState: "idle",
        isConversationLoading: true,
      };

    case "conversationLoaded":
      return {
        ...state,
        conversationId: action.conversationId,
        messages: action.messages,
        input: "",
        chatState: "idle",
        error: null,
        isConversationLoading: false,
      };

    case "conversationLoadFailed":
      return {
        ...state,
        error: action.message,
        isConversationLoading: false,
      };

    case "reset":
      return {
        ...createInitialChatSessionState(),
        archiveRevision: state.archiveRevision,
      };
  }
}
