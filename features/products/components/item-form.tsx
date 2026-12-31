import { ChevronDown, Trash2 } from "lucide-react";
import { useState, type ReactNode } from "react";
import { MutationForm } from "@/components/mutation-form";
import { useDeleteDialog } from "@/components/use-delete-dialog";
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
    <details className="group mb-5 overflow-hidden rounded-xl border bg-white">
      <summary className="flex min-h-12 cursor-pointer items-center gap-3 px-4 font-semibold hover:bg-soft
        focus-visible:inset-ring-2 focus-visible:inset-ring-brand [&::-webkit-details-marker]:hidden">
        <ChevronDown aria-hidden="true" className="size-4 shrink-0 transition-transform group-open:rotate-180" />
        <span className="shrink-0">{title}</span>
        {summary && (
          <span className="ml-auto truncate text-sm font-normal text-muted-foreground">
            {summary}
          </span>
        )}
      </summary>
      <div className="border-t p-4">{children}</div>
    </details>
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
      <div className="flex flex-wrap items-center gap-2.5">
        <button type="submit" className="cursor-pointer rounded-lg bg-brand px-4 py-2.5 text-[13px] font-semibold text-white hover:bg-brand-dark focus-visible:outline-brand">
          Add
        </button>
        {children}
      </div>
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
  const [open, setOpen] = useState(false);
  const [pending, setPending] = useState(false);
  const dialog = useDeleteDialog(open, pending, () => setOpen(false));

  return (
    <>
      <button
        type="button"
        className="flex cursor-pointer items-center gap-1.5 rounded-lg bg-destructive px-4 py-2.5 text-white hover:bg-destructive/90 focus-visible:outline-brand sm:ml-auto"
        aria-haspopup="dialog"
        onClick={(event) => {
          event.currentTarget.focus();
          setOpen(true);
        }}
      >
        <Trash2 aria-hidden="true" className="size-4" />
        Delete
      </button>
      {open && (
        <dialog
          {...dialog}
          aria-labelledby="delete-product-title"
          aria-describedby="delete-product-description"
        >
          <div className="p-6 font-normal">
            <h2 id="delete-product-title" className="text-lg font-semibold">Delete product?</h2>
            <p id="delete-product-description" className="mt-3 text-sm wrap-anywhere text-muted-foreground">
              This will permanently delete <strong>{item.name}</strong> and its
              scrape results, price history, lowest price records and alerts. This cannot be undone.
              {isDemo && " The demo resets when you refresh the page."}
            </p>
            <MutationForm endpoint="/api/mutations/delete-item" onPendingChange={setPending} className="mt-6 grid gap-3">
              <input type="hidden" name="id" value={item.id} />
              <div className="flex flex-col-reverse gap-2 text-sm font-semibold sm:flex-row sm:justify-end">
                <button
                  type="button"
                  disabled={pending}
                  onClick={() => dialog.ref.current?.close()}
                  className="rounded-xl border border-line bg-white px-4 py-2 text-ink enabled:hover:bg-soft focus-visible:outline-brand disabled:opacity-50"
                >
                  Cancel
                </button>
                <button
                  type="submit"
                  disabled={pending}
                  className="rounded-xl bg-destructive px-4 py-2 text-white enabled:hover:bg-destructive/90 focus-visible:outline-brand disabled:opacity-50"
                >
                  Delete Product
                </button>
              </div>
            </MutationForm>
          </div>
        </dialog>
      )}
    </>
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

      <div className="mt-3 flex flex-wrap items-center gap-2.5 text-[13px] font-semibold">
        <button
          type="submit"
          form="save-item-form"
          disabled={Boolean(item.archived_at)}
          className="rounded-lg bg-brand px-4 py-2.5 text-white enabled:cursor-pointer enabled:hover:bg-brand-dark focus-visible:outline-brand disabled:opacity-50"
        >
          Save Changes
        </button>
        {!item.archived_at && (
          <button
            type="submit"
            form="archive-item-form"
            className="cursor-pointer rounded-lg border border-line bg-white px-4 py-2.5 text-ink hover:bg-soft focus-visible:outline-brand"
          >
            Archive Item
          </button>
        )}
        <DeleteProductDialog item={item} />
      </div>

      {!item.archived_at && (
        <MutationForm id="archive-item-form" endpoint="/api/mutations/archive-item">
          <input type="hidden" name="id" value={id} />
        </MutationForm>
      )}
    </ItemFormPanel>
  );
}
