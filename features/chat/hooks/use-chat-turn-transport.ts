// This hook adapts React lifecycle to the deterministic chat transport controller. It never owns browser-visible chat state.
import { useCallback, useEffect, useRef } from "react";
import {
  ChatTurnTransportController,
  type ExecuteTurnOptions,
} from "@/features/chat/hooks/chat-turn-transport-controller";
import { sendChatRequest } from "@/features/chat/api";
import type { ChatResponse } from "@/features/chat/types";

export function useChatTurnTransport() {
  const controllerRef = useRef<ChatTurnTransportController<ChatResponse> | null>(
    null,
  );

  if (controllerRef.current === null) {
    controllerRef.current = new ChatTurnTransportController(sendChatRequest);
  }

  const executeTurn = useCallback((options: ExecuteTurnOptions) => {
    return controllerRef.current!.execute(options);
  }, []);

  const resetTurnTransport = useCallback(() => {
    controllerRef.current?.reset();
  }, []);

  useEffect(() => {
    return () => {
      controllerRef.current?.reset();
    };
  }, []);

  return {
    executeTurn,
    resetTurnTransport,
  };
}
