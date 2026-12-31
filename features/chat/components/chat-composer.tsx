// This component renders only the chat text input and send button; session state and network behavior stay in useChatSession.
import { useRef, type FormEvent, type KeyboardEvent } from "react";
import { LoaderCircleIcon, SendIcon } from "lucide-react";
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
    <div className="rounded-3xl border bg-white p-3">
      {isDemo && (
        <p className="mb-2 px-2 text-sm text-muted-foreground">
          Read-only demo. In the local app, ask to track, find, edit or delete a product.
        </p>
      )}
      {!isDemo && (
        <div className="mb-3 flex flex-wrap items-center gap-2 text-xs font-semibold">
          <div role="group" aria-label="Chat mode" className="flex gap-1 rounded-xl bg-muted p-1">
            {modes.map(({ value, label }) => (
              <button
                key={value}
                type="button"
                className="h-7 rounded-xl px-2.5 enabled:hover:bg-accent focus-visible:outline-brand disabled:opacity-50 aria-pressed:border aria-pressed:bg-background aria-pressed:shadow-sm"
                aria-pressed={mode === value}
                disabled={isThinking}
                onClick={() => onModeChange(value)}
              >
                {label}
              </button>
            ))}
          </div>
          {mode === "fixed" && (
            <div role="group" aria-label="Product commands" className="flex flex-wrap gap-1">
              {commands.map((command) => (
                <button
                  key={command}
                  type="button"
                  className="h-7 rounded-xl px-2.5 font-mono enabled:hover:bg-accent focus-visible:outline-brand disabled:opacity-50"
                  disabled={isThinking}
                  onClick={() => insertCommand(command)}
                >
                  {command}
                </button>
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
        <button
          type="submit"
          disabled={!canSend}
          className="flex min-h-16 items-center justify-center gap-2.5 rounded-2xl bg-brand text-sm font-semibold text-white enabled:hover:bg-brand-dark focus-visible:outline-brand disabled:opacity-50"
        >
          {isThinking ? (
            <>
              <LoaderCircleIcon className="animate-spin" />
              Thinking
            </>
          ) : (
            <>
              <SendIcon />
              Send
            </>
          )}
        </button>
      </form>
    </div>
  );
}
