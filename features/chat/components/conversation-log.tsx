// This panel shows the active conversation and scrolls to follow new messages.
import { useEffect, useRef } from "react";
import { isDemo } from "@/lib/mode";
import { Badge } from "@/components/ui/badge";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { ProductReply } from "@/features/chat/components/product-reply";
import type { ChatMessage } from "@/features/chat/types";

interface ConversationLogProps {
  messages: ChatMessage[];
  modelName: string | null;
  isThinking: boolean;
  error: string | null;
}

const noModelLabel = "no ai model connected";

export function ConversationLog({ messages, modelName, isThinking, error }: ConversationLogProps) {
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
      <CardHeader className="flex shrink-0 flex-wrap items-baseline justify-between gap-x-3 gap-y-1 border-b p-0 pb-4">
        <CardTitle className="text-xl">
          <h2 id="conversation-log-title">{isDemo ? "How to create a product" : "Conversation log"}</h2>
        </CardTitle>
        <p role="status" className="text-sm text-muted-foreground [overflow-wrap:anywhere]">
          {modelName ?? noModelLabel}
        </p>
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
                  className="mb-1.5 h-auto min-h-5 max-w-full whitespace-normal px-2 text-xs text-muted-foreground [overflow-wrap:anywhere]"
                >
                  {isUser ? "You" : message.productAction ? "Assistant" : (message.modelName?.trim() || noModelLabel)}
                </Badge>
                {message.productAction ? (
                  <ProductReply
                    action={message.productAction}
                    content={message.content}
                    current={index === messages.length - 1}
                  />
                ) : (
                  <p className="whitespace-pre-wrap text-sm leading-6 [overflow-wrap:anywhere]">
                    {message.content}
                  </p>
                )}
              </article>
            );
          })}

          {isThinking && (
            <p className="mr-auto animate-pulse rounded-2xl border bg-muted px-3 py-2 text-sm text-muted-foreground">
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
