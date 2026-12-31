// This panel shows the active conversation and scrolls to follow new messages.
import { useEffect, useRef } from "react";
import { isDemo } from "@/lib/mode";
import { Card, CardContent } from "@/components/ui/card";
import { ProductReply } from "@/features/chat/components/product-reply";
import type { ChatMessage } from "@/features/chat/types";

interface ConversationLogProps {
  messages: ChatMessage[];
  isThinking: boolean;
  error: string | null;
}

export function ConversationLog({ messages, isThinking, error }: ConversationLogProps) {
  const viewportRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const viewport = viewportRef.current;
    if (viewport) {
      viewport.scrollTop = isDemo ? 0 : viewport.scrollHeight;
    }
  }, [messages, isThinking, error]);

  return (
    <Card
      role="region"
      aria-labelledby="conversation-log-title"
      className="h-88 min-h-0 min-w-0 gap-3 overflow-hidden rounded-3xl p-4 xl:h-auto"
    >
      <h2 id="conversation-log-title" className="border-b pb-3 text-xl font-semibold">
        {isDemo ? "How to create a product" : "Conversation log"}
      </h2>

      <CardContent
        ref={viewportRef}
        role="region"
        aria-label="Conversation messages"
        tabIndex={0}
        className="min-h-0 flex-1 overflow-y-auto overscroll-contain rounded-xl focus-visible:outline-ring"
      >
        <div className="flex flex-col gap-3 pr-2">
          {messages.map((message, index) => {
            const isUser = message.role === "user";
            return (
              <article
                key={`${message.role}-${index}`}
                aria-label={isUser ? "Your message" : "Assistant reply"}
                className={`max-w-[90%] rounded-2xl px-4 py-2 ${
                  isUser ? "self-end rounded-br-sm bg-brand/20" : "self-start rounded-bl-sm bg-muted/70"
                }`}
              >
                {message.productAction ? (
                  <ProductReply
                    action={message.productAction}
                    content={message.content}
                    current={index === messages.length - 1}
                  />
                ) : (
                  <p className="whitespace-pre-wrap text-sm/6 wrap-anywhere">
                    {message.content}
                  </p>
                )}
              </article>
            );
          })}

          {isThinking && (
            <p className="self-start animate-pulse rounded-2xl rounded-bl-sm bg-muted px-4 py-2 text-sm text-muted-foreground">
              Thinking…
            </p>
          )}

          {error && (
            <p role="alert" className="rounded-2xl border border-destructive/30 bg-destructive/5 px-3 py-2 text-sm text-destructive [overflow-wrap:anywhere]">
              {error}
            </p>
          )}
        </div>
      </CardContent>
    </Card>
  );
}
