import { StrictMode } from "react";
import { ChatPanel } from "@/features/chat/components/chat-panel";

export function ChatPage() {
  return (
    <StrictMode>
      <ChatPanel />
    </StrictMode>
  );
}
