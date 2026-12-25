import { useCallback, useEffect, useRef, useState } from "react";
import type { Page } from "@/lib/contracts";
import { listConversations } from "../api";
import type { ConversationArchiveItem } from "../types";

type Archive = Page<ConversationArchiveItem>;

export function useConversationArchive(revision: number) {
  const [archive, setArchive] = useState<Archive>({ page: 0, items: [], hasNext: false });
  const [isLoading, setIsLoading] = useState(true);
  const [failedPage, setFailedPage] = useState<number | null>(null);
  const [deletions, setDeletions] = useState(0);
  const pending = useRef<AbortController | null>(null);

  const load = useCallback(async (page: number) => {
    pending.current?.abort();
    const controller = new AbortController();
    pending.current = controller;
    setIsLoading(true);
    setFailedPage(null);
    try {
      const result = await listConversations(page, controller.signal);
      if (controller.signal.aborted) return;
      setArchive((current) => {
        if (page === 1) return result;
        // A conversation can move between pages while another tab is updating it.
        const seen = new Set(current.items.map((item) => item.id));
        return { ...result, items: [...current.items, ...result.items.filter((item) => !seen.has(item.id))] };
      });
    } catch {
      if (!controller.signal.aborted) setFailedPage(page);
    } finally {
      if (!controller.signal.aborted) setIsLoading(false);
    }
  }, []);

  useEffect(() => {
    void load(1);
    return () => pending.current?.abort();
  }, [load, revision, deletions]);

  function remove(id: string) {
    setArchive((current) => ({ ...current, items: current.items.filter((item) => item.id !== id) }));
    // Deletion shifts every subsequent offset. Restart before allowing another page request.
    setDeletions((count) => count + 1);
  }

  return {
    conversations: archive.items,
    isLoading,
    hasNext: archive.hasNext,
    failed: failedPage !== null,
    loadMore: () => load(failedPage ?? archive.page + 1),
    remove,
  };
}
