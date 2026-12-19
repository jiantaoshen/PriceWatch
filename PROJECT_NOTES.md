<!-- This file summarizes current engineering scope, invariants, and code ownership. Installation instructions belong in WINDOWS_SETUP.md. Keep ownership entries synchronized with the implementation when responsibilities move between files. -->
# Project notes

PriceWatch includes a text chat frontend and a separate local inference service in `backend/AiAvatar.Backend/`.

## Responsibility split

```text
Qwen
→ dialogue semantics
→ response language
→ emotion
→ gesture intent

ASP.NET Core / C#
→ validation
→ server-authoritative conversation state and model context budget
→ chat-turn orchestration, serialization, idempotency, and atomic persistence
→ motion policy
→ model status and per-reply model metadata

React / Vite
→ text input and conversation log
→ browser session lifecycle
→ model naming from health, replies, and archived messages
```

## Core invariants

- `data/ai-avatar.sqlite3` is the authoritative source of chat history and inference telemetry. PriceWatch stores product data in `data/pricewatch.sqlite3`.
- The frontend sends `conversationId`, a stable `turnId`, and the current message. The backend reconstructs conversation history.
- The backend owns model-context construction. The current user message is kept intact, and persisted history is added as recent contiguous complete turns within the configured context window and output reserve.
- `ConversationContextPolicy` owns the deterministic context budget. `ConversationHistoryReader` selects complete turns. The configured chat provider consumes the selected model context.
- LLamaSharp retains one in-memory KV context. It reuses only the exact token prefix of the latest committed prompt for the same conversation. It builds each prompt from SQLite-selected history and clears or trims the native context before inference.
- A completed chat turn is persisted atomically. Retrying the same logical operation reuses its `turnId` and must not duplicate the turn.
- Different turns for the same conversation are serialized by the backend so a later turn cannot generate from history that excludes an earlier in-flight turn. Different conversations remain independent.
- Reset creates a new browser session and discards late replies and archive loads from the previous session.
- Text generation is single-flight per browser session. The active LLM turn owns the transport until completion or reset.
- `backend/AiAvatar.Backend/appsettings.json` holds the inference and chat database settings.
- Deterministic policy, parser, transaction/idempotency, concurrency, context-budget, and async lifecycle behavior must have automated regression coverage before additional feature work expands those paths.

## Code ownership

```text
components/chat/ChatPanel.tsx
→ page composition only

components/chat/ChatComposer.tsx
→ text input + send UI only

components/chat/hooks/chatSessionState.ts
→ reducer state + browser-session transitions

components/chat/hooks/useChatSession.ts
→ high-level browser chat/session orchestration

components/chat/hooks/useChatTurnTransport.ts
→ React adapter for the chat request lifecycle

components/chat/hooks/chatTurnTransportController.ts
→ deterministic text single-flight + AbortController + retry turnId state machine

backend/AiAvatar.Backend/Endpoints/*
→ HTTP route binding/response behavior; application policy stays in services

backend/AiAvatar.Backend/Services/ChatTurnService.cs
→ chat-turn orchestration and idempotency

backend/AiAvatar.Backend/Services/Concurrency/ConversationTurnGate.cs
→ process-local serialization of turns for the same conversation

backend/AiAvatar.Backend/Services/Persistence/ChatTurnRepository.cs
→ completed-turn lookup/idempotency recovery + atomic conversation/user/assistant/LLM-telemetry commit

backend/AiAvatar.Backend/Services/Persistence/ConversationHistoryReader.cs
→ SQLite-backed recent contiguous complete-turn selection for model context

backend/AiAvatar.Backend/Services/Persistence/ConversationArchiveReader.cs
→ archived messages and their persisted model names

backend/AiAvatar.Backend/Services/Persistence/ConversationTitlePolicy.cs
→ deterministic conversation-title formatting policy

backend/AiAvatar.Backend/Services/LocalModel/ConversationContextPolicy.cs
→ deterministic conservative context-budget calculation and message-cost estimation

backend/AiAvatar.Backend/Services/AvatarDecisionOutput.cs
→ shared avatar JSON parsing, semantic validation, and motion policy

backend/AiAvatar.Backend/Services/LocalModel/LLamaSharpChatDecisionGenerator.cs
→ in-process GGUF inference, chat templating, and constrained JSON generation

backend/AiAvatar.Backend/Services/LocalModel/ConversationPromptCache.cs
→ commit-bound conversation ownership and exact token-prefix matching for the single KV context

backend/AiAvatar.Backend.Tests/*
→ backend policy, parsing, SQLite persistence, context, and concurrency regression tests

components/chat/tests/*
→ frontend single-flight, reset, retry, and model metadata regression tests
```

## Documentation ownership

Do not duplicate installation steps or runtime policy lists here.

- `README.md` - overview, architecture, model downloads, and quick start.
- `WINDOWS_SETUP.md` - Windows prerequisites, dependency installation, startup, verification, and recovery.
- `VOICE_TTS_SETUP_WINDOWS.md` — historical Kokoro notes and benchmark results.
- `PROJECT_NOTES.md` — current engineering boundaries, invariants, and code ownership. When an ownership boundary moves in code, update this file in the same change.

Future areas may include RAG, long-term memory, LoRA/preference tuning, and Live2D/3D rendering.
