import { ChevronDown, Trash2 } from "lucide-react";
import { useState, type ReactNode } from "react";
import { MutationForm } from "@/components/mutation-form";
import { Button, ButtonRow } from "@/components/ui/button";
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from "@/components/ui/collapsible";
import {
  Dialog, DialogClose, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle, DialogTrigger,
} from "@/components/ui/dialog";
import { Field, FieldDescription, FieldLabel } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import type { ItemDetails, Product, ItemSource } from "@/features/products/types";
import { text } from "@/lib/format";
import { isDemo } from "@/lib/mode";

type Props = Pick<ItemDetails, "item" | "sources"> & { id: string };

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
      <Field>
        <FieldLabel htmlFor="item-name">Name</FieldLabel>
        <Input
          id="item-name"
          name="name"
          defaultValue={text(item?.name)}
          maxLength={500}
          required
        />
      </Field>

      <div className="grid grid-cols-1 gap-5 md:grid-cols-2">
        <Field>
          <FieldLabel htmlFor="item-target-price">Target Price</FieldLabel>
          <Input
            id="item-target-price"
            name="target_price"
            type="number"
            min="0"
            step="any"
            defaultValue={text(item?.target_price)}
          />
        </Field>
        <Field>
          <FieldLabel htmlFor="item-currency">Currency</FieldLabel>
          <Input
            id="item-currency"
            name="currency"
            defaultValue={item ? text(item.currency) : "SEK"}
            maxLength={3}
            required
          />
        </Field>
      </div>
    </>
  );
}

function SourceFields({ currentSource }: { currentSource?: ItemSource }) {
  return (
    <>
      <Field>
        <FieldLabel htmlFor="item-store">Store Name</FieldLabel>
        <Input
          id="item-store"
          name="store"
          defaultValue={text(currentSource?.store)}
          maxLength={200}
          required={Boolean(currentSource)}
          aria-describedby="item-source-help"
        />
      </Field>
      <Field>
        <FieldLabel htmlFor="item-product-url">Product URL</FieldLabel>
        <Input
          id="item-product-url"
          name="url"
          type="url"
          defaultValue={text(currentSource?.url)}
          maxLength={2048}
          placeholder="https://..."
          aria-describedby="item-source-help"
        />
        <FieldDescription id="item-source-help">
          {currentSource
            ? "Changing the store or URL archives this source and keeps its price history."
            : "Enter a store name to add a source. Include a URL for automatic checks."}
        </FieldDescription>
      </Field>
      <Field>
        <FieldLabel htmlFor="item-notes">Notes</FieldLabel>
        <Input
          id="item-notes"
          name="note"
          defaultValue={text(currentSource?.note)}
          maxLength={2000}
        />
      </Field>
    </>
  );
}

export function AddItemForm({ children }: { children?: ReactNode }) {
  return (
    <MutationForm className="flex flex-col gap-3" endpoint="/api/mutations/save-item">
      <ItemFields />
      <SourceFields />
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
            This will permanently delete <strong>{item.name}</strong> and all its active and archived sources,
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

export function ItemForm({ id, item, sources }: Props) {
  const hasMultipleSources = sources.length > 1;
  const currentSource = sources.length === 1 ? sources[0] : undefined;

  return (
    <ItemFormPanel title="Item Settings" summary={text(currentSource?.store)}>
      <MutationForm id="save-item-form" className="flex flex-col gap-3" endpoint="/api/mutations/save-item">
        <input type="hidden" name="id" value={id} />
        <ItemFields item={item} />

        {hasMultipleSources ? (
          <FieldDescription>Archive the extra sources to edit the current source.</FieldDescription>
        ) : (
          <>
            <input type="hidden" name="current_source_id" value={text(currentSource?.id)} />
            <SourceFields currentSource={currentSource} />
          </>
        )}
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
