import { catalog, productUrl } from "@/lib/demo/catalog";
import type { ChatMessage, ConversationSnapshot, ProductAction } from "./types";

export const sampleModel = "Qwen3 4B (demo)";

type Draft = NonNullable<ProductAction["draft"]>;
type Listing = (typeof catalog)[keyof typeof catalog];

function draft(listing: Listing, target = listing.target): Draft {
  const quantity = "quantity" in listing ? listing.quantity : 1;
  return {
    id: listing.id, name: listing.name, store: listing.store, url: productUrl(listing),
    targetPrice: target, currency: "SEK", quantity,
    unit: "unit" in listing ? listing.unit : "item",
    unitPrice: target / quantity,
  };
}

function user(content: string): ChatMessage {
  return { role: "user", content };
}

function reply(status: ProductAction["status"], draft: Draft, content: string): ChatMessage {
  return { role: "assistant", content, productAction: { status, draft } };
}

function example(title: string, date: string, product: Draft, steps: ChatMessage[]): ConversationSnapshot {
  return {
    id: `newitem-${product.id}`, title, createdAtUtc: date, updatedAtUtc: date,
    messages: [
      ...steps,
      reply("preview", product, "Review the details and reply ok to create the product."),
      user("ok"),
      reply("created", product, `Created ${product.name}. Tracking is on.`),
    ],
  };
}

export function createSampleConversations() {
  const lamp = draft(catalog.lamp);
  const coffee = draft(catalog.coffee);
  const keyboard = draft(catalog.keyboard);
  const original = draft(catalog.keyboard, 1000);

  return [
    example("Create a product", "2026-12-18T14:00:00Z", lamp, [
      user(`newitem: ${lamp.url} ${lamp.name} target price is ${lamp.targetPrice} kr`),
    ]),
    example("Fill in a missing name", "2026-12-16T09:30:00Z", coffee, [
      user(`newitem: ${coffee.url} target price ${coffee.targetPrice} kr qty ${coffee.quantity} ${coffee.unit}`),
      reply("incomplete", { ...coffee, name: null }, "What is the product name?"),
      user(catalog.coffee.name),
    ]),
    example("Adjust the target price", "2026-12-13T10:15:00Z", keyboard, [
      user(`newitem: ${original.url} ${original.name} target price ${original.targetPrice} kr`),
      reply("preview", original, "Review the details. You can adjust the target before confirming."),
      user("Lower the target price by 10% and keep everything else the same."),
    ]),
  ];
}
