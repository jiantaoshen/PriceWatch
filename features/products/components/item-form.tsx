import { ChevronDown } from "lucide-react";
import type { ReactNode } from "react";
import { MutationForm } from "@/components/mutation-form";
import { Button, ButtonRow } from "@/components/ui/button";
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from "@/components/ui/collapsible";
import { Field, FieldDescription, FieldLabel } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import type { ItemDetails, Product, ItemSource } from "@/features/products/types";
import { text } from "@/lib/format";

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

      <div className="grid grid-cols-1 gap-5 md:grid-cols-2">
        <Field>
          <FieldLabel htmlFor="item-comparison-quantity">Comparison Quantity</FieldLabel>
          <Input
            id="item-comparison-quantity"
            name="comparison_quantity"
            type="number"
            min="0.0001"
            step="any"
            defaultValue={item ? text(item.comparison_quantity) : "1"}
            required
          />
        </Field>
        <Field>
          <FieldLabel htmlFor="item-unit">Unit</FieldLabel>
          <Input
            id="item-unit"
            name="unit"
            defaultValue={text(item?.unit)}
            placeholder={item ? undefined : "kg / L / item"}
          />
        </Field>
      </div>

      <Field orientation="horizontal">
        <Input
          id="item-tracking-enabled"
          name="tracking_enabled"
          type="checkbox"
          defaultChecked={item ? Boolean(item.tracking_enabled) : true}
        />
        <FieldLabel htmlFor="item-tracking-enabled">Enable Tracking</FieldLabel>
      </Field>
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
            : "Enter a store name to add a source."}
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

export function ItemForm({ id, item, sources }: Props) {
  const hasMultipleSources = sources.length > 1;
  const currentSource = sources.length === 1 ? sources[0] : undefined;

  return (
    <ItemFormPanel title="Item Settings" summary={text(currentSource?.store)}>
      <MutationForm className="flex flex-col gap-3" endpoint="/api/mutations/save-item">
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

        <ButtonRow>
          <Button type="submit" variant="brand" size="compact" disabled={Boolean(item.archived_at)}>
            Save Changes
          </Button>
          {!item.archived_at && (
            <Button type="submit" variant="destructive-outline" size="compact" form="archive-item-form">
              Archive Item
            </Button>
          )}
        </ButtonRow>
      </MutationForm>

      {!item.archived_at && (
        <MutationForm id="archive-item-form" endpoint="/api/mutations/archive-item">
          <input type="hidden" name="id" value={id} />
        </MutationForm>
      )}
    </ItemFormPanel>
  );
}
