import { StrictMode } from "react";
import { ChatPanel } from "../../components/chat/ChatPanel";

export default function ChatPage() {
  return (
    <main className="chat-theme isolate flex flex-1 flex-col bg-muted p-4 text-foreground xl:min-h-[34rem] xl:basis-0">
      <StrictMode>
        <ChatPanel />
      </StrictMode>
    </main>
  );
}
