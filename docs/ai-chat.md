# Local AI chat

[Home](../README.md) · [Model setup](setup.md#model-for-local-chat) · [Engineering decisions](decisions.md) · [Benchmarks](benchmarks.md)

The home page is a text chat backed by a local GGUF model. LLamaSharp runs inference inside the .NET process. Conversations and model telemetry live in `data/ai-avatar.sqlite3`. The chat API accepts messages and conversation IDs. It cannot look up your tracked products.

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
| `GET /ai/api/conversations` | List conversation titles, timestamps, and message counts |
| `GET /ai/api/conversations/{id}` | Read a saved conversation and message-level model names |
| `DELETE /ai/api/conversations/{id}` | Delete the conversation, invalidate cached context, and return HTTP 204 |

A first turn has a null conversation ID. Generate a fresh GUID for each new logical turn. For later turns, use the `conversationId` returned by the server.

```json
{
  "conversationId": null,
  "turnId": "4adb77b0-7bee-4373-a41a-39f1d5189a39",
  "message": "How do I compare two package sizes?"
}
```

The server reconstructs history. Clients send only the IDs and current message. The reply text is in `decision.speech`. This field carries text even though its name comes from an earlier avatar interface. The model also produces structured language, emotion, and gesture information. C# validates the output and applies motion policy. The UI displays text and model metadata without audio or animation.

## What happens during a turn

1. [The composer](../features/chat/components/chat-composer.tsx) submits input to [useChatSession](../features/chat/hooks/use-chat-session.ts). [ChatPanel](../features/chat/components/chat-panel.tsx) assembles the archive, log, and composer. The [reducer](../features/chat/hooks/chat-session-state.ts) displays the pending user message immediately.
2. [useChatTurnTransport](../features/chat/hooks/use-chat-turn-transport.ts) connects React to the [transport controller](../features/chat/hooks/chat-turn-transport-controller.ts). Only one send can be active per browser session. Retrying the same message in the same session and conversation reuses the failed turn's ID.
3. [ChatTurnService](../backend/AiAvatar.Backend/Services/ChatTurnService.cs) acquires a [conversation lock](../backend/AiAvatar.Backend/Services/Concurrency/ConversationTurnGate.cs) before checking for an existing result. A matching completed turn returns its saved response. The lock spans the history read, inference, and commit.
4. [ConversationHistoryReader](../backend/AiAvatar.Backend/Services/Persistence/ConversationHistoryReader.cs) selects complete recent turns within the [context budget](../backend/AiAvatar.Backend/Services/LocalModel/ConversationContextPolicy.cs). [LLamaSharpChatDecisionGenerator](../backend/AiAvatar.Backend/Services/LocalModel/LLamaSharpChatDecisionGenerator.cs) applies the model template and generates constrained JSON. [AvatarDecisionOutput](../backend/AiAvatar.Backend/Services/AvatarDecisionOutput.cs) parses and validates it.
5. [ChatTurnRepository](../backend/AiAvatar.Backend/Services/Persistence/ChatTurnRepository.cs) commits the conversation, user and assistant messages, and inference telemetry in one transaction. Only then can that prompt be reused. [ConversationTitlePolicy](../backend/AiAvatar.Backend/Services/Persistence/ConversationTitlePolicy.cs) formats titles. [ConversationArchiveReader](../backend/AiAvatar.Backend/Services/Persistence/ConversationArchiveReader.cs) reads persisted messages and model names.

A later turn in the same conversation waits for the earlier turn to commit or fail. Different conversations have independent conversation locks. The single native inference context still processes one generation at a time.

## Context and cache behavior

The [default settings](../backend/AiAvatar.Backend/appsettings.json) use a 4,096-token context, a 280-token output limit, a 128-token safety reserve, and temperature 0.55. The browser caps input at 2,000 characters. [Server validation](../backend/AiAvatar.Backend/Services/ChatRequestValidator.cs) enforces a 4,000-character ceiling and a context budget. These settings differ from the controlled [raw inference experiment](benchmarks.md#raw-inference).

The backend keeps the current message intact and adds a contiguous sequence of recent, complete user and assistant turns. History outside the budget stays in SQLite. The generator checks the final token count after applying the template.

The generator retains one native key/value context. [ConversationPromptCache](../backend/AiAvatar.Backend/Services/LocalModel/ConversationPromptCache.cs) tracks which conversation and prompt can reuse it. A matching conversation can reuse the exact token prefix of the last committed prompt. When the history window shifts, the generator trims the cache to the matching prefix and decodes at least the final prompt token again. Switching conversations, canceling generation, or deleting the cached conversation prevents stale reuse. SQLite remains the source of truth.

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
| Malformed model output | Validate the JSON, decision fields, and motion policy before accepting a turn. | [Backend policy and parser tests](../backend/AiAvatar.Backend.Tests) |
| Demo isolation | Browsing the demo archive uses sample data. Writes are rejected without contacting a backend. | [Frontend API tests](../tests/frontend/api.test.mts) |
