# Local AI chat

[Home](../README.md) · [Model setup](setup.md#model-for-local-chat) · [Engineering decisions](decisions.md) · [Benchmarks](benchmarks.md)

The home page is a text chat backed by a local GGUF model. LLamaSharp runs inference inside the .NET process. Conversations and model telemetry live in `data/ai-avatar.sqlite3`. The local app handles product commands through the PriceWatch API.

## Product commands

Start both services with `npm run dev`. Use a separate message for each step.

Choose **Natural language** to let Qwen identify the action and extract details from your request. Choose **Fixed commands** to use the four shortcuts without model inference.

| Fixed command | Natural language example | What happens next |
| --- | --- | --- |
| `@read Sony XM5` | How much is the Sony XM5 now? | See the store, link, current price and target price without confirmation. |
| `@create Notebook https://paperbay.example/book 100 kr` | Track Notebook at https://paperbay.example/book for 100 kr. | [Review a new product draft](newitem.md) or fill in missing details. |
| `@update Stadium shoes` | Lower the target for the Stadium shoes by 20 percent. | Select an active product. In fixed mode, enter the new value, such as `price -20%`. |
| `@delete Sony XM4` | Delete the Sony XM4 headphones. | Select an active or archived product and review the permanent deletion warning. |

Search matches all keywords, in any order, against the name, store and product ID. Partial words work. Price lookup includes active and archived products. A dash indicates missing information. Use `next` to see more results when offered. To edit or delete a product, reply with the number beside it, even for a single match.

Starting a fixed command replaces any pending draft in the same conversation. If a previous create is unconfirmed, resolve it or reply `cancel` first. Search results are saved in the conversation history.

PriceWatch applies the requested changes to the draft after you select an item. You can revise the preview with a message such as `name: Trail shoes` or `currency EUR`, or paste a new URL. A new URL updates the store from its domain.

Only `yes` or `ok` on its own confirms the latest preview. Capitalization and surrounding spaces are ignored. Reply `cancel` to discard it. If the selected product has changed since the search, start again to review the current details. If the result is uncertain, check Products before trying again.

**Deletion is permanent.** It also removes the selected product's price history, best prices, scrape results and alerts. Shared scrape runs and saved chat messages remain.

## Use the conversation archive

Type a message and press **Enter** to send. **Shift+Enter** inserts a line break. The first reply can take longer because it loads the model. Select an archived conversation to resume it. **New conversation** clears the current session and preserves saved conversations. Deleting a conversation removes its saved messages after confirmation.

The log header initially uses `modelName` from the health endpoint. A new reply uses `telemetry.model`. Archived messages display the model recorded with each reply, so switching models does not relabel old messages. The fallback label is `no ai model connected`.

The static demo includes [three read-only examples](../features/chat/demo.ts) of [creating a product](newitem.md). Choose an example to review the draft, see a missing name supplied or a target price adjusted, and follow **View product** to its sample listing. No model or backend is contacted.

## HTTP contract

The paths below include the Vite `/ai` prefix. A direct call to the service on port 5191 omits that prefix. See the [frontend client](../features/chat/api.ts) and [ASP.NET endpoints](../backend/AiAvatar.Backend/Endpoints).

| Request | Purpose |
| --- | --- |
| `GET /ai/health` | Check backend status, provider, model file presence, name, and diagnostic message |
| `POST /ai/api/chat` | Submit one user turn and return its committed reply |
| `GET /ai/api/conversations?page=1` | Return `{ page, items, hasNext }` with up to 30 summaries, most recently updated first. Pages start at 1 and default to 1. Select **Load more** for the next page. |
| `GET /ai/api/conversations/{id}` | Read a saved conversation and message-level model names |
| `DELETE /ai/api/conversations/{id}` | Delete the conversation, invalidate cached context, and return HTTP 204 |

A first turn has a null conversation ID. Generate a fresh GUID for each new logical turn. For later turns, use the `conversationId` returned by the server.
The optional `mode` field accepts `natural` (the default) and `fixed`.

```json
{
  "conversationId": null,
  "turnId": "4adb77b0-7bee-4373-a41a-39f1d5189a39",
  "message": "How do I compare two package sizes?"
}
```

The server reconstructs history. A successful response contains the reply text in the top-level `content` field, matching the messages in the archive. It also includes `conversationId`, `assistantMessageId`, and the model's `telemetry`. Product command replies use the same text field, with a `productAction` and null telemetry. The browser sends `visibleProductId` with the ID of the visible candidate list or draft. The server retrieves the product ID from the selected database result saved in the conversation.

The API returns HTTP 400 for invalid input, 404 for a missing conversation, and 409 when a turn ID belongs to another conversation or message. A retry of the same turn returns the original reply and message ID.

## What happens during a turn

1. [The composer](../features/chat/components/chat-composer.tsx) submits input to [useChatSession](../features/chat/hooks/use-chat-session.ts). [ChatPage](../app/pages/chat.tsx) assembles the archive, log, and composer. The [reducer](../features/chat/hooks/chat-session-state.ts) displays the pending user message immediately.
2. [useChatTurnTransport](../features/chat/hooks/use-chat-turn-transport.ts) connects React to the [transport controller](../features/chat/hooks/chat-turn-transport-controller.ts). Only one send can be active per browser session. Retrying the same message in the same session and conversation reuses the failed turn's ID.
3. [ChatTurnService](../backend/AiAvatar.Backend/Services/ChatTurnService.cs) acquires a [conversation lock](../backend/AiAvatar.Backend/Services/Concurrency/ConversationTurnGate.cs) before checking for an existing result. A matching completed turn returns its saved response. The lock spans the history read, inference, and commit.
4. [ProductCommandService](../backend/AiAvatar.Backend/Services/Products/ProductCommandService.cs) handles product requests and follow-ups from the last saved assistant message. C# parses fixed commands and Qwen interprets natural-language requests. [PriceWatchClient](../backend/AiAvatar.Backend/Services/Products/PriceWatchClient.cs) uses the read-only chat query to retrieve candidates and their product IDs. After confirmation, it uses the same `POST /api/mutations/save-item` or `POST /api/mutations/delete-item` route as the product page. PriceWatch checks the selected product version inside the write transaction for edits and deletions.
5. For ordinary chat, [ConversationHistoryReader](../backend/AiAvatar.Backend/Services/Persistence/ConversationHistoryReader.cs) selects complete recent turns within the [context budget](../backend/AiAvatar.Backend/Services/LocalModel/ConversationContextPolicy.cs). [LLamaSharpChatGenerator](../backend/AiAvatar.Backend/Services/LocalModel/LLamaSharpChatGenerator.cs) applies the model template and generates text until the model ends the reply or reaches the token limit. [ChatReply](../backend/AiAvatar.Backend/Models/ChatReply.cs) trims the output, handles empty replies, and truncates long replies at 1,200 UTF-16 code units with an ellipsis. Only product intent extraction uses a JSON grammar.
6. [ChatTurnRepository](../backend/AiAvatar.Backend/Services/Persistence/ChatTurnRepository.cs) commits the conversation, user and assistant messages, product action and any inference telemetry in one transaction. Only then can that prompt be reused. [ConversationTitlePolicy](../backend/AiAvatar.Backend/Services/Persistence/ConversationTitlePolicy.cs) formats titles. [ConversationArchiveReader](../backend/AiAvatar.Backend/Services/Persistence/ConversationArchiveReader.cs) reads persisted messages and model names.

A later turn in the same conversation waits for the earlier turn to commit or fail. Different conversations have independent conversation locks. The single native inference context still processes one generation at a time.

## Context and cache behavior

The [default settings](../backend/AiAvatar.Backend/appsettings.json) use a 4,096-token context, a 280-token output limit, a 128-token safety reserve, and temperature 0.55. The browser caps input at 2,000 characters. [Server validation](../backend/AiAvatar.Backend/Services/ChatRequestValidator.cs) enforces a 4,000-character ceiling and a context budget. These settings differ from the controlled [raw inference experiment](benchmarks.md#raw-inference).

The backend keeps the current message intact and adds a contiguous sequence of recent, complete user and assistant turns. History outside the budget stays in SQLite. The generator checks the final token count after applying the template.

The generator retains one native key/value context. [ConversationPromptCache](../backend/AiAvatar.Backend/Services/LocalModel/ConversationPromptCache.cs) tracks which conversation and prompt can reuse it. A matching conversation can reuse the exact token prefix of the last committed prompt. When the history window shifts, the generator trims the cache to the matching prefix and decodes at least the final prompt token again. Switching conversations, canceling generation, or deleting the cached conversation prevents stale reuse. SQLite remains the source of truth.

Qwen3.5 request classification keeps an in-memory snapshot of a fixed token prefix before the user message. The generator restores it only when the prefix matches, then processes the rest of the prompt. Conversation text and prior model output stay outside this snapshot.

## Regression matrix

Keep deterministic coverage for the following behaviors when changing the request lifecycle. Run the [verification commands](setup.md#verify) from the repository root.

| Scenario | Expected behavior | Automated coverage |
| --- | --- | --- |
| Double send | The second send cannot replace an active request or append another pending message. | [Transport tests](../features/chat/tests/chat-turn-transport-controller.test.mts) |
| Reset during inference | Reset aborts transport, drops stale completions, and clears the pending message. Session changes also invalidate earlier archive loads. | [Transport](../features/chat/tests/chat-turn-transport-controller.test.mts) and [reducer](../features/chat/tests/chat-session-state.test.mts) tests cover pending sends. |
| Failure while typing | Keep the newer draft. Restore the failed text only if the input is empty. | [Reducer tests](../features/chat/tests/chat-session-state.test.mts) |
| Missing model metadata | Earlier message labels survive a reply with no model name. | [Reducer tests](../features/chat/tests/chat-session-state.test.mts) |
| Retry after a failed response | A repeat of the same logical turn uses its original ID and cannot duplicate the committed turn. | [Transport](../features/chat/tests/chat-turn-transport-controller.test.mts) and [repository](../backend/AiAvatar.Backend.Tests/ChatTurnRepositoryTests.cs) tests |
| History exceeds the budget | Keep complete turns and avoid starting history with an orphaned assistant reply. | [History reader tests](../backend/AiAvatar.Backend.Tests/ConversationHistoryReaderTests.cs) |
| Concurrent turns | The second turn observes the first committed turn in the same conversation. | [Service concurrency](../backend/AiAvatar.Backend.Tests/ChatTurnServiceConcurrencyTests.cs) and [turn gate](../backend/AiAvatar.Backend.Tests/ConversationTurnGateTests.cs) tests |
| Prompt ownership changes | Reuse requires a matching conversation and committed prefix. | [Prompt cache tests](../backend/AiAvatar.Backend.Tests/ConversationPromptCacheTests.cs) |
| Text output | Preserve embedded braces, line breaks, and model metadata. Handle empty and overlong replies. | [Reply tests](../backend/AiAvatar.Backend.Tests/ChatReplyTests.cs) |
| Chat response | Return text at the root, preserve product previews on retry, and report missing conversations and turn conflicts. | [Endpoint tests](../backend/AiAvatar.Backend.Tests/ChatEndpointsTests.cs) |
| Demo isolation | Browsing the demo archive uses sample data. Writes are rejected without contacting a backend. | [Frontend API tests](../tests/frontend/api.test.mts) |
