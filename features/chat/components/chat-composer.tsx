// This component renders only the chat text input and send button; session state and network behavior stay in useChatSession.
import { useRef, type FormEvent, type KeyboardEvent } from "react";
import { LoaderCircleIcon, SendIcon } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { isDemo } from "@/lib/mode";
import type { ChatMode } from "@/features/chat/types";

const modes = [
  { value: "natural", label: "Natural language" },
  { value: "fixed", label: "Fixed commands" },
] as const;
const commands = ["@create", "@read", "@update", "@delete"] as const;

interface ChatComposerProps {
  value: string;
  mode: ChatMode;
  canSend: boolean;
  isThinking: boolean;
  onChange: (value: string) => void;
  onModeChange: (mode: ChatMode) => void;
  onSend: () => void;
}

export function ChatComposer({
  value,
  mode,
  canSend,
  isThinking,
  onChange,
  onModeChange,
  onSend,
}: ChatComposerProps) {
  const inputRef = useRef<HTMLTextAreaElement>(null);

  function insertCommand(command: (typeof commands)[number]) {
    const text = value.trimStart();
    const [first] = text.split(/\s/, 1);
    const previous = commands.find((entry) => entry === first.toLowerCase());
    onChange(`${command} ${previous ? text.slice(previous.length).trimStart() : text}`);
    inputRef.current?.focus();
  }

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    onSend();
  }

  function handleKeyDown(event: KeyboardEvent<HTMLTextAreaElement>) {
    if (event.key === "Enter" && !event.shiftKey && !event.nativeEvent.isComposing) {
      event.preventDefault();
      event.currentTarget.form?.requestSubmit();
    }
  }

  return (
    <Card className="rounded-3xl py-0 shadow-sm">
      <CardContent className="p-3">
        {isDemo && (
          <p className="mb-2 px-2 text-sm text-muted-foreground">
            Read-only demo. In the local app, ask to track, find, edit or delete a product.
          </p>
        )}
        {!isDemo && (
          <div className="mb-3 flex flex-wrap items-center gap-2">
            <div role="group" aria-label="Chat mode" className="flex gap-1 rounded-xl bg-muted p-1">
              {modes.map(({ value, label }) => (
                <Button
                  key={value}
                  type="button"
                  size="xs"
                  variant={mode === value ? "outline" : "ghost"}
                  aria-pressed={mode === value}
                  disabled={isThinking}
                  onClick={() => onModeChange(value)}
                >
                  {label}
                </Button>
              ))}
            </div>
            {mode === "fixed" && (
              <div role="group" aria-label="Product commands" className="flex flex-wrap gap-1">
                {commands.map((command) => (
                  <Button
                    key={command}
                    type="button"
                    size="xs"
                    variant="ghost"
                    className="font-mono"
                    disabled={isThinking}
                    onClick={() => insertCommand(command)}
                  >
                    {command}
                  </Button>
                ))}
              </div>
            )}
          </div>
        )}
        <form
          className="grid grid-cols-1 gap-3 md:grid-cols-[minmax(0,1fr)_9rem]"
          onSubmit={handleSubmit}
        >
          <label htmlFor="chat-input" className="sr-only">
            Message
          </label>
          <textarea
            className="field-sizing-content min-h-16 w-full resize-none rounded-2xl border px-4 py-3
              placeholder:text-muted-foreground focus:outline-2 focus:outline-brand disabled:opacity-50"
            id="chat-input"
            ref={inputRef}
            value={value}
            onChange={(event) => onChange(event.target.value)}
            onKeyDown={handleKeyDown}
            disabled={isDemo}
            placeholder={isDemo ? "Choose an example to see how it works"
              : mode === "fixed" ? "Enter a command or reply to the current step…"
                : "Ask about a price or a product change…"}
            rows={2}
            maxLength={2000}
          />
          <Button
            type="submit"
            variant="brand"
            size="lg"
            disabled={!canSend}
            className="min-h-16 rounded-2xl"
          >
            {isThinking ? (
              <>
                <LoaderCircleIcon data-icon="inline-start" className="animate-spin" />
                Thinking
              </>
            ) : (
              <>
                <SendIcon data-icon="inline-start" />
                Send
              </>
            )}
          </Button>
        </form>
      </CardContent>
    </Card>
  );
}
