// This component lays out the conversation archive, messages, and text input.
import { ChatComposer } from "@/components/chat/ChatComposer";
import { ConversationLog } from "@/components/chat/ConversationLog";
import { ConversationSidebar } from "@/components/chat/ConversationSidebar";
import { useChatSession } from "@/components/chat/hooks/useChatSession";

export function ChatPanel() {
  const chat = useChatSession();

  return (
    <div className="mx-auto grid w-full max-w-[1600px] grid-cols-1 gap-4 xl:min-h-0 xl:flex-1 xl:grid-rows-[minmax(0,1fr)] xl:grid-cols-[18rem_minmax(0,1fr)] 2xl:grid-cols-[20rem_minmax(0,1fr)]">
      <ConversationSidebar
        activeConversationId={chat.conversationId}
        archiveRevision={chat.archiveRevision}
        isConversationLoading={chat.isConversationLoading}
        onSelectConversation={(conversationId) =>
          void chat.loadConversation(conversationId)
        }
        onNewConversation={chat.resetConversation}
      />

      <div className="grid min-h-0 min-w-0 grid-rows-[minmax(0,1fr)_auto] gap-4">
        <ConversationLog
          messages={chat.messages}
          modelName={chat.modelName}
          isThinking={chat.isThinking}
          error={chat.error}
        />

        <ChatComposer
          value={chat.input}
          canSend={chat.canSend}
          isThinking={chat.isThinking}
          onChange={chat.setInput}
          onSend={() => void chat.sendMessage()}
        />
      </div>
    </div>
  );
}
