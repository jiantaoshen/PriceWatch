// This hook adapts React lifecycle to the deterministic chat transport controller. It never owns browser-visible chat state.
import { useCallback, useEffect, useRef } from "react";
import {
  ChatTurnTransportController,
  type ExecuteTurnOptions,
} from "@/components/chat/hooks/chatTurnTransportController";
import { sendChatRequest } from "@/components/chat/lib/api";
import type { AvatarChatResponse } from "@/components/chat/types/chat";

export function useChatTurnTransport() {
  const controllerRef = useRef<ChatTurnTransportController<AvatarChatResponse> | null>(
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
