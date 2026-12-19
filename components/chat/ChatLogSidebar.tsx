// This sidebar shows the active conversation and follows new messages within its own scroll area.
import { useEffect, useRef } from "react";
import { Badge } from "@/components/ui/badge";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import type { ChatMessage } from "@/components/chat/types/chat";

interface ChatLogSidebarProps {
  messages: ChatMessage[];
  isThinking: boolean;
}

export function ChatLogSidebar({ messages, isThinking }: ChatLogSidebarProps) {
  const viewportRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const viewport = viewportRef.current;
    if (viewport) {
      viewport.scrollTop = viewport.scrollHeight;
    }
  }, [messages, isThinking]);

  return (
    <Card
      role="complementary"
      aria-labelledby="conversation-log-title"
      className="h-88 min-h-0 min-w-0 gap-3 overflow-hidden rounded-3xl p-4 xl:h-full"
    >
      <CardHeader className="shrink-0 gap-0 border-b p-0 pb-4">
        <p className="text-xs font-bold uppercase tracking-widest text-primary">
          Session history
        </p>
        <CardTitle className="text-xl">
          <h2 id="conversation-log-title">Conversation log</h2>
        </CardTitle>
      </CardHeader>

      <CardContent
        ref={viewportRef}
        role="region"
        aria-label="Conversation messages"
        tabIndex={0}
        className="min-h-0 flex-1 overflow-y-auto overscroll-contain rounded-xl focus-visible:outline-ring"
      >
        <div className="flex flex-col gap-2 pr-2">
          {messages.map((message, index) => {
            const isUser = message.role === "user";
            return (
              <article
                key={`${message.role}-${index}`}
                className={`max-w-[90%] rounded-2xl border px-3 py-2 ${
                  isUser
                    ? "ml-auto border-primary/20 bg-primary/10"
                    : "mr-auto border-border bg-muted"
                }`}
              >
                <Badge
                  variant="outline"
                  className="mb-1.5 h-5 px-2 text-xs uppercase tracking-wider text-muted-foreground"
                >
                  {isUser ? "You" : "Avatar"}
                </Badge>
                <p className="whitespace-pre-wrap text-sm leading-6 [overflow-wrap:anywhere]">
                  {message.content}
                </p>
              </article>
            );
          })}

          {isThinking && (
            <article className="mr-auto rounded-2xl border bg-muted px-3 py-2">
              <Badge
                variant="outline"
                className="mb-1.5 h-5 px-2 text-xs uppercase tracking-wider text-muted-foreground"
              >
                Avatar
              </Badge>
              <p className="animate-pulse text-sm text-muted-foreground">...</p>
            </article>
          )}
        </div>
      </CardContent>
    </Card>
  );
}
