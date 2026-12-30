import { useEffect, useReducer, useRef, useState } from "react";
import {
  chatSessionReducer,
  createInitialChatSessionState,
} from "@/features/chat/hooks/chat-session-state";
import { useChatTurnTransport } from "@/features/chat/hooks/use-chat-turn-transport";
import { isDemo } from "@/lib/mode";
import { getChatModelName, getConversation, initialConversation } from "@/features/chat/api";
import type { ChatMode } from "@/features/chat/types";

export function useChatSession() {
  const [state, dispatch] = useReducer(
    chatSessionReducer,
    initialConversation,
    createInitialChatSessionState,
  );
  const sessionIdRef = useRef(0);
  const [mode, setMode] = useState<ChatMode>("natural");
  const conversationLoadAbortRef = useRef<AbortController | null>(null);
  const { executeTurn, resetTurnTransport } = useChatTurnTransport();
  const isThinking = state.chatState === "thinking";
  const canSend = !isDemo && state.input.trim().length > 0 && !isThinking && !state.isConversationLoading;

  useEffect(() => {
    const controller = new AbortController();

    async function loadModelName() {
      // The service may still be starting. A later reply can supply the model name.
      const modelName = await getChatModelName(controller.signal).catch(() => null);
      if (!controller.signal.aborted) dispatch({ type: "modelStatusLoaded", modelName });
    }

    void loadModelName();
    return () => {
      controller.abort();
      conversationLoadAbortRef.current?.abort();
    };
  }, []);

  async function sendMessage() {
    if (!canSend) return;

    const text = state.input.trim();
    const sessionId = sessionIdRef.current;
    const action = state.messages.at(-1)?.productAction;

    try {
      const completed = await executeTurn({
        sessionId,
        conversationId: state.conversationId,
        message: text,
        mode,
        visibleProductId: action?.draft?.id ?? action?.selectionId ?? "",
        onStart: () => dispatch({
          type: "sendStarted",
          userMessage: { role: "user", content: text },
        }),
      });

      if (!completed || sessionIdRef.current !== sessionId) return;
      dispatch({ type: "sendSucceeded", response: completed.response });
    } catch (caught) {
      if (sessionIdRef.current !== sessionId) return;

      dispatch({
        type: "sendFailed",
        message: caught instanceof Error ? caught.message : "Unknown local-model error.",
        retryMessage: text,
      });
    }
  }

  async function loadConversation(conversationId: string) {
    if (conversationId === state.conversationId && !state.isConversationLoading) return;

    const sessionId = ++sessionIdRef.current;
    resetTurnTransport();
    conversationLoadAbortRef.current?.abort();

    const controller = new AbortController();
    conversationLoadAbortRef.current = controller;
    dispatch({ type: "conversationLoadStarted" });

    try {
      const conversation = await getConversation(conversationId, controller.signal);
      if (controller.signal.aborted || sessionIdRef.current !== sessionId) return;

      dispatch({
        type: "conversationLoaded",
        conversationId: conversation.id,
        messages: conversation.messages,
      });
    } catch (caught) {
      if (controller.signal.aborted || sessionIdRef.current !== sessionId) return;

      dispatch({
        type: "conversationLoadFailed",
        message: caught instanceof Error ? caught.message : "Unable to load the local conversation archive.",
      });
    } finally {
      if (conversationLoadAbortRef.current === controller) {
        conversationLoadAbortRef.current = null;
      }
    }
  }

  function resetConversation() {
    sessionIdRef.current += 1;
    resetTurnTransport();
    conversationLoadAbortRef.current?.abort();
    conversationLoadAbortRef.current = null;
    dispatch({ type: "reset" });
  }

  return {
    messages: state.messages,
    modelName: state.modelName,
    conversationId: state.conversationId,
    input: state.input,
    setInput: (value: string) => dispatch({ type: "inputChanged", value }),
    mode,
    setMode,
    isThinking,
    error: state.error,
    canSend,
    isConversationLoading: state.isConversationLoading,
    archiveRevision: state.archiveRevision,
    sendMessage,
    loadConversation,
    resetConversation,
  };
}
