import { ChevronDown, Trash2 } from "lucide-react";
import { useState, type ReactNode } from "react";
import { MutationForm } from "@/components/mutation-form";
import { Button, ButtonRow } from "@/components/ui/button";
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from "@/components/ui/collapsible";
import {
  Dialog, DialogClose, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle, DialogTrigger,
} from "@/components/ui/dialog";
import type { Product } from "@/features/products/types";
import { text } from "@/lib/format";
import { isDemo } from "@/lib/mode";

type Props = { id: string; item: Product };

function ItemFormPanel({ title, summary, children }: {
  title: string;
  summary?: string;
  children: ReactNode;
}) {
  return (
    <Collapsible className="mb-5 overflow-hidden rounded-xl border border-line bg-white">
      <CollapsibleTrigger
        type="button"
        className="group flex min-h-12 w-full cursor-pointer items-center gap-3 px-4 text-left font-semibold hover:bg-soft focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-brand"
      >
        <ChevronDown
          aria-hidden="true"
          className="size-4 shrink-0 transition-transform group-data-panel-open:rotate-180"
        />
        <span className="shrink-0">{title}</span>
        {summary && (
          <span className="ml-auto min-w-0 truncate text-sm font-normal text-muted-foreground">
            {summary}
          </span>
        )}
      </CollapsibleTrigger>

      <CollapsibleContent keepMounted className="border-t border-line p-4">
        {children}
      </CollapsibleContent>
    </Collapsible>
  );
}

function ItemFields({ item }: { item?: Product }) {
  return (
    <>
      <div role="group" className="flex flex-col gap-2 text-sm">
        <label className="font-medium" htmlFor="item-name">Name</label>
        <input
          className="rounded-lg border px-3 py-2.5 focus:outline-2 focus:outline-brand"
          id="item-name"
          name="name"
          defaultValue={text(item?.name)}
          maxLength={500}
          required
        />
      </div>

      <div className="grid grid-cols-1 gap-5 md:grid-cols-2">
        <div role="group" className="flex flex-col gap-2 text-sm">
          <label className="font-medium" htmlFor="item-target-price">Target Price</label>
          <input
            className="rounded-lg border px-3 py-2.5 focus:outline-2 focus:outline-brand"
            type="number"
            id="item-target-price"
            name="target_price"
            min="0"
            step="any"
            defaultValue={text(item?.target_price)}
          />
        </div>
        <div role="group" className="flex flex-col gap-2 text-sm">
          <label className="font-medium" htmlFor="item-currency">Currency</label>
          <input
            className="rounded-lg border px-3 py-2.5 focus:outline-2 focus:outline-brand"
            id="item-currency"
            name="currency"
            defaultValue={item ? text(item.currency) : "SEK"}
            maxLength={3}
            required
          />
        </div>
      </div>
    </>
  );
}

function ListingFields({ item }: { item?: Product }) {
  return (
    <>
      <div role="group" className="flex flex-col gap-2 text-sm">
        <label className="font-medium" htmlFor="item-store">Store Name</label>
        <input
          className="rounded-lg border px-3 py-2.5 focus:outline-2 focus:outline-brand"
          id="item-store"
          name="store"
          defaultValue={text(item?.store)}
          maxLength={200}
          aria-describedby="item-listing-help"
        />
      </div>
      <div role="group" className="flex flex-col gap-2 text-sm">
        <label className="font-medium" htmlFor="item-product-url">Product URL</label>
        <input
          className="rounded-lg border px-3 py-2.5 focus:outline-2 focus:outline-brand"
          type="url"
          id="item-product-url"
          name="url"
          defaultValue={text(item?.url)}
          maxLength={2048}
          placeholder="https://..."
          aria-describedby="item-listing-help"
        />
        <p id="item-listing-help" className="text-muted-foreground">
          {item?.store
            ? "Changing the store or URL clears the current price until the next successful check. Price history is kept."
            : "Enter a store name and product URL for automatic checks."}
        </p>
      </div>
      <div role="group" className="flex flex-col gap-2 text-sm">
        <label className="font-medium" htmlFor="item-notes">Notes</label>
        <input
          className="rounded-lg border px-3 py-2.5 focus:outline-2 focus:outline-brand"
          id="item-notes"
          name="note"
          defaultValue={text(item?.note)}
          maxLength={2000}
        />
      </div>
    </>
  );
}

export function AddItemForm({ children }: { children?: ReactNode }) {
  return (
    <MutationForm className="flex flex-col gap-3" endpoint="/api/mutations/save-item">
      <ItemFields />
      <ListingFields />
      <ButtonRow>
        <Button type="submit" variant="brand" size="compact">Add</Button>
        {children}
      </ButtonRow>
    </MutationForm>
  );
}

export function AddItemPanel() {
  return (
    <ItemFormPanel title="Add Item">
      <AddItemForm />
    </ItemFormPanel>
  );
}

function DeleteProductDialog({ item }: { item: Product }) {
  const [pending, setPending] = useState(false);

  return (
    <Dialog onOpenChange={(_, event) => { if (pending) event.cancel(); }}>
      <DialogTrigger render={<Button type="button" variant="destructive" size="compact" className="sm:ml-auto" />}>
        <Trash2 aria-hidden="true" className="size-4" />
        Delete
      </DialogTrigger>
      <DialogContent showCloseButton={false} className="max-h-[90dvh] w-[calc(100%-2rem)] max-w-md overflow-y-auto p-6">
        <DialogHeader className="gap-3">
          <DialogTitle>Delete product?</DialogTitle>
          <DialogDescription className="wrap-anywhere">
            This will permanently delete <strong>{item.name}</strong> and its
            scrape results, price history, lowest price records and alerts. This cannot be undone.
            {isDemo && " The demo resets when you refresh the page."}
          </DialogDescription>
        </DialogHeader>
        <MutationForm endpoint="/api/mutations/delete-item" onPendingChange={setPending} className="mt-6 grid gap-3">
          <input type="hidden" name="id" value={item.id} />
          <DialogFooter>
            <DialogClose render={<Button type="button" variant="secondary-outline" disabled={pending} />}>
              Cancel
            </DialogClose>
            <Button type="submit" variant="destructive" disabled={pending}>Delete Product</Button>
          </DialogFooter>
        </MutationForm>
      </DialogContent>
    </Dialog>
  );
}

export function ItemForm({ id, item }: Props) {
  return (
    <ItemFormPanel title="Item Settings" summary={text(item.store)}>
      <MutationForm id="save-item-form" className="flex flex-col gap-3" endpoint="/api/mutations/save-item">
        <input type="hidden" name="id" value={id} />
        <input type="hidden" name="listing_revision" value={item.listing_revision} />
        <ItemFields item={item} />
        <ListingFields item={item} />
      </MutationForm>

      <ButtonRow className="mt-3">
        <Button type="submit" variant="brand" size="compact" form="save-item-form" disabled={Boolean(item.archived_at)}>
          Save Changes
        </Button>
        {!item.archived_at && (
          <Button type="submit" variant="secondary-outline" size="compact" form="archive-item-form">
            Archive Item
          </Button>
        )}
        <DeleteProductDialog item={item} />
      </ButtonRow>

      {!item.archived_at && (
        <MutationForm id="archive-item-form" endpoint="/api/mutations/archive-item">
          <input type="hidden" name="id" value={id} />
        </MutationForm>
      )}
    </ItemFormPanel>
  );
}
