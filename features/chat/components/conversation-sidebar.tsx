// This component renders the conversation archive and session controls.
import { useMemo, useRef, useState } from "react";
import {
  LoaderCircleIcon,
  MessageSquareTextIcon,
  PlusIcon,
  Trash2Icon,
  XIcon,
} from "lucide-react";
import { useDeleteDialog } from "@/components/use-delete-dialog";
import { isDemo } from "@/lib/mode";
import { deleteConversation } from "@/features/chat/api";
import { useConversationArchive } from "@/features/chat/hooks/use-conversation-archive";
import type { ConversationArchiveItem } from "@/features/chat/types";

interface ConversationSidebarProps {
  activeConversationId: string | null;
  archiveRevision: number;
  isConversationLoading: boolean;
  onSelectConversation: (conversationId: string) => void;
  onNewConversation: () => void;
}

function observeArchiveOverflow(viewport: HTMLDivElement | null) {
  if (!viewport) return;

  // Only add a Tab stop when the archive can actually scroll.
  const observer = new ResizeObserver(() => {
    const scrollable = viewport.scrollHeight > viewport.clientHeight || viewport.scrollWidth > viewport.clientWidth;
    viewport.tabIndex = scrollable ? 0 : -1;
  });
  observer.observe(viewport);
  if (viewport.firstElementChild) observer.observe(viewport.firstElementChild);
  return () => observer.disconnect();
}

export function ConversationSidebar({
  activeConversationId,
  archiveRevision,
  isConversationLoading,
  onSelectConversation,
  onNewConversation,
}: ConversationSidebarProps) {
  const { conversations, isLoading, hasNext, failed, loadMore, remove } = useConversationArchive(archiveRevision);
  const [conversationToDelete, setConversationToDelete] =
    useState<ConversationArchiveItem | null>(null);
  const [isDeleting, setIsDeleting] = useState(false);
  const [deleteError, setDeleteError] = useState<string | null>(null);
  const dialog = useDeleteDialog(conversationToDelete !== null, isDeleting, () => setConversationToDelete(null));
  const newConversationButton = useRef<HTMLButtonElement>(null);

  const dateFormatter = useMemo(
    () =>
      new Intl.DateTimeFormat("en-US", {
        month: "short",
        day: "numeric",
        hour: "2-digit",
        minute: "2-digit",
      }),
    [],
  );

  function requestDelete(conversation: ConversationArchiveItem) {
    setDeleteError(null);
    setConversationToDelete(conversation);
  }

  async function confirmDelete() {
    if (!conversationToDelete || isDeleting) {
      return;
    }

    const deletingConversation = conversationToDelete;
    setIsDeleting(true);
    setDeleteError(null);

    try {
      await deleteConversation(deletingConversation.id);
      remove(deletingConversation.id);

      if (activeConversationId === deletingConversation.id) {
        onNewConversation();
      }

      dialog.ref.current?.close();
      setConversationToDelete(null);
      newConversationButton.current?.focus();
    } catch (caught) {
      setDeleteError(
        caught instanceof Error ? caught.message : "Failed to delete the conversation. Please try again.",
      );
    } finally {
      setIsDeleting(false);
    }
  }

  return (
    <>
      <div
        role="complementary"
        aria-labelledby="conversation-archive-title"
        className="flex h-52 flex-col gap-3 overflow-hidden rounded-3xl border bg-white p-4 xl:h-full"
      >
        <div className="flex items-center justify-between gap-3 border-b pb-4">
          <h2 id="conversation-archive-title" className="truncate text-xl font-semibold">
            {isDemo ? "Examples" : "Conversation archive"}
          </h2>
          <button
            ref={newConversationButton}
            type="button"
            className="grid size-9 shrink-0 place-items-center rounded-xl border bg-background shadow-sm enabled:hover:bg-accent focus-visible:outline-brand disabled:opacity-50"
            title="New conversation"
            aria-label="New conversation"
            disabled={isDemo}
            onClick={onNewConversation}
          >
            <PlusIcon />
          </button>
        </div>

        <div
          ref={observeArchiveOverflow}
          role="region"
          aria-labelledby="conversation-archive-title"
          className="min-h-0 flex-1 overflow-y-auto rounded-xl focus-visible:outline-brand"
        >
          <div className="flex flex-col gap-2 pr-2">
            {isLoading && conversations.length === 0 && (
              <div className="flex items-center gap-2 rounded-2xl border bg-muted px-3 py-4 text-sm text-muted-foreground">
                <LoaderCircleIcon className="size-4 animate-spin" />
                Loading conversation archive...
              </div>
            )}

            {!isLoading && !failed && conversations.length === 0 && (
              <div className="rounded-2xl border border-dashed px-3 py-5 text-center text-sm text-muted-foreground">
                No saved conversations yet.
              </div>
            )}

            {conversations.map((conversation) => {
              const isActive = conversation.id === activeConversationId;

              return (
                <div key={conversation.id} className="relative">
                  <button
                    type="button"
                    disabled={isConversationLoading || isDeleting}
                    onClick={() => onSelectConversation(conversation.id)}
                    className={`block w-full rounded-2xl border p-3 pr-11 text-left font-semibold focus-visible:outline-brand disabled:cursor-wait disabled:opacity-60 ${
                      isActive
                        ? "border-primary/50 bg-primary/10"
                        : "bg-card hover:bg-muted"
                    }`}
                    aria-current={isActive ? "true" : undefined}
                  >
                    <span className="flex items-start gap-2">
                      <MessageSquareTextIcon className="mt-0.5 size-4 shrink-0 text-muted-foreground" />
                      <span className="min-w-0 flex-1">
                        <strong className="block truncate text-sm font-semibold">
                          {conversation.title || "Untitled conversation"}
                        </strong>
                        <span className="mt-1 flex items-center justify-between gap-2 text-xs text-muted-foreground">
                          <span>{formatMessageCount(conversation.messageCount)}</span>
                          <time dateTime={conversation.updatedAtUtc}>
                            {formatArchiveDate(
                              conversation.updatedAtUtc,
                              dateFormatter,
                            )}
                          </time>
                        </span>
                      </span>
                    </span>
                  </button>

                  <button
                    type="button"
                    className="absolute top-1.5 right-1.5 rounded-xl p-1 text-destructive enabled:hover:bg-destructive/10 focus-visible:outline-brand disabled:opacity-50"
                    title="Delete conversation"
                    aria-haspopup="dialog"
                    aria-label={`Delete conversation: ${conversation.title || "Untitled conversation"}`}
                    disabled={isDemo || isConversationLoading || isDeleting}
                    onClick={(event) => {
                      event.currentTarget.focus();
                      requestDelete(conversation);
                    }}
                  >
                    <Trash2Icon />
                  </button>
                </div>
              );
            })}
            {failed && (
              <p role="alert" className="text-center text-sm text-destructive">
                Unable to load the conversation archive.
              </p>
            )}
            {(hasNext || failed) && (
              <button
                type="button"
                disabled={isLoading || isDeleting}
                onClick={() => void loadMore()}
                className="flex h-9 items-center justify-center gap-2 rounded-xl border bg-background text-sm font-semibold enabled:hover:bg-accent focus-visible:outline-brand disabled:opacity-50"
              >
                {isLoading && <LoaderCircleIcon className="animate-spin" />}
                {failed ? "Retry" : "Load more"}
              </button>
            )}
          </div>
        </div>
      </div>

      {conversationToDelete && (
        <dialog
          {...dialog}
          aria-labelledby="delete-conversation-title"
          aria-describedby="delete-conversation-description"
        >
          <div className="p-6">
            <h2 id="delete-conversation-title" className="pr-6 text-lg font-semibold">Delete conversation?</h2>
            <p id="delete-conversation-description" className="mt-2 text-sm wrap-anywhere text-muted-foreground">
              Delete “{conversationToDelete.title || "Untitled conversation"}”? This conversation and its message history will be permanently deleted. This action cannot be undone.
            </p>
            {deleteError && <p role="alert" className="mt-4 text-sm text-destructive">{deleteError}</p>}
            <div className="mt-6 flex flex-col-reverse gap-2 text-sm font-semibold sm:flex-row sm:justify-end">
              <button
                type="button"
                disabled={isDeleting}
                onClick={() => dialog.ref.current?.close()}
                className="rounded-xl border bg-background px-4 py-2 enabled:hover:bg-accent focus-visible:outline-brand disabled:opacity-50"
              >
                Cancel
              </button>
              <button
                type="button"
                disabled={isDeleting}
                onClick={() => void confirmDelete()}
                className="flex items-center justify-center gap-2 rounded-xl bg-destructive px-4 py-2 text-white enabled:hover:bg-destructive/90 focus-visible:outline-brand disabled:opacity-50"
              >
                {isDeleting && <LoaderCircleIcon className="animate-spin" />}
                Delete
              </button>
            </div>
            {!isDeleting && (
              <button
                type="button"
                className="absolute top-3 right-3 rounded-xl p-1 hover:bg-accent focus-visible:outline-brand"
                aria-label="Close"
                onClick={() => dialog.ref.current?.close()}
              >
                <XIcon />
              </button>
            )}
          </div>
        </dialog>
      )}
    </>
  );
}

function formatMessageCount(count: number): string {
  return `${count} ${count === 1 ? "message" : "messages"}`;
}

function formatArchiveDate(
  value: string,
  formatter: Intl.DateTimeFormat,
): string {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? "—" : formatter.format(date);
}
