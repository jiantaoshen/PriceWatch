// This component lays out the conversation archive, messages, and text input.
import { ChatComposer } from "@/features/chat/components/chat-composer";
import { ConversationLog } from "@/features/chat/components/conversation-log";
import { ConversationSidebar } from "@/features/chat/components/conversation-sidebar";
import { useChatSession } from "@/features/chat/hooks/use-chat-session";


export function ChatPage() {
  const chat = useChatSession();

  return (
    <div className="grid w-full grid-cols-1 gap-4 xl:min-h-0 xl:flex-1 xl:grid-rows-[minmax(0,1fr)] xl:grid-cols-[18rem_minmax(0,1fr)] 2xl:grid-cols-[20rem_minmax(0,1fr)]">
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
          mode={chat.mode}
          canSend={chat.canSend}
          isThinking={chat.isThinking}
          onChange={chat.setInput}
          onModeChange={chat.setMode}
          onSend={() => void chat.sendMessage()}
        />
      </div>
    </div>
  );
}
