import type { ConversationSnapshot } from "./types";

export const sampleModel = "Qwen3 4B (demo)";

function conversation(id: string, title: string, date: string, turns: [string, string][]): ConversationSnapshot {
  return {
    id, title, createdAtUtc: date, updatedAtUtc: date,
    messages: turns.flatMap(([question, answer]) => [
      { role: "user", content: question },
      { role: "assistant", content: answer, modelName: sampleModel },
    ]),
  };
}

export function createSampleConversations() {
  return [
    conversation("unit-prices", "Comparing coffee prices", "2026-12-18T14:00:00Z", [
      ["A 500 g bag of coffee costs 119 SEK. What does that cost per kilo?",
        "238 SEK per kilo. The bag weighs half a kilo, so double the price."],
      ["Is a 750 g bag for 165 SEK a better deal?",
        "Yes. It costs 220 SEK per kilo, so you save 18 SEK per kilo with the larger bag."],
    ]),
    conversation("discount", "Calculating a discount", "2026-12-16T09:30:00Z", [
      ["A lamp went from 499 SEK to 449 SEK. How much is the discount?",
        "You save 50 SEK. Divide 50 by the original price of 499 to get a discount of about 10%."],
    ]),
    conversation("swedish", "Shopping in Swedish", "2026-12-13T10:15:00Z", [
      ["How do I ask if a product is in stock in Swedish?",
        "You can say “Finns den här i lager?” It means “Is this one in stock?”"],
    ]),
  ];
}
