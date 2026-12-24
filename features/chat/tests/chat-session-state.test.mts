import assert from "node:assert/strict";
import test from "node:test";

import {
  chatSessionReducer,
  createInitialChatSessionState,
} from "../hooks/chat-session-state.ts";

const userMessage = { role: "user" as const, content: "hello" };

test("reset while LLM is thinking removes the optimistic user message and returns to idle", () => {
  const initial = createInitialChatSessionState();
  const thinking = chatSessionReducer(initial, {
    type: "sendStarted",
    userMessage,
  });

  assert.equal(thinking.chatState, "thinking");
  assert.equal(thinking.messages.at(-1)?.content, "hello");

  const reset = chatSessionReducer(thinking, { type: "reset" });

  assert.equal(reset.chatState, "idle");
  assert.equal(reset.conversationId, null);
  assert.equal(reset.input, "");
  assert.equal(reset.error, null);
  assert.equal(reset.messages.length, initial.messages.length);
  assert.deepEqual(reset.messages, initial.messages);
});

test("single-flight send failure removes exactly its optimistic user message and restores retry input", () => {
  const initial = createInitialChatSessionState();
  const thinking = chatSessionReducer(initial, {
    type: "sendStarted",
    userMessage,
  });

  const failed = chatSessionReducer(thinking, {
    type: "sendFailed",
    message: "temporary failure",
    retryMessage: "hello",
  });

  assert.equal(failed.chatState, "error");
  assert.equal(failed.input, "hello");
  assert.equal(failed.error, "temporary failure");
  assert.deepEqual(failed.messages, initial.messages);
});

test("text replies carry the model name when the backend provides one", () => {
  const initial = createInitialChatSessionState();
  assert.equal(initial.modelName, null);
  const ready = chatSessionReducer(initial, { type: "modelStatusLoaded", modelName: " Qwen3:4b " });
  assert.equal(ready.modelName, "Qwen3:4b");

  const replied = chatSessionReducer(initial, {
    type: "sendSucceeded",
    response: {
      conversationId: "conversation-1",
      content: "Hello from the model",
      telemetry: { model: " Qwen3:4b " },
    },
  });
  assert.equal(replied.conversationId, "conversation-1");
  assert.equal(replied.modelName, "Qwen3:4b");
  assert.equal(chatSessionReducer(replied, { type: "modelStatusLoaded", modelName: null }), replied);
  assert.deepEqual(replied.messages.at(-1), {
    role: "assistant",
    content: "Hello from the model",
    modelName: "Qwen3:4b",
  });
  assert.equal(chatSessionReducer(replied, { type: "reset" }).modelName, "Qwen3:4b");

  const unnamed = chatSessionReducer(replied, {
    type: "sendSucceeded",
    response: {
      conversationId: "conversation-1",
      content: "Hello without model metadata",
    },
  });
  assert.equal(unnamed.modelName, null);
  assert.equal(unnamed.messages.at(-1)?.content, "Hello without model metadata");
  assert.equal(unnamed.messages.at(-1)?.modelName, undefined);
  assert.equal(unnamed.messages[0]?.modelName, "Qwen3:4b");
});

test("a failed request preserves a newer draft", () => {
  const thinking = chatSessionReducer(createInitialChatSessionState(), { type: "sendStarted", userMessage });
  const draft = chatSessionReducer(thinking, { type: "inputChanged", value: "next message" });
  const failed = chatSessionReducer(draft, {
    type: "sendFailed", message: "timeout", retryMessage: userMessage.content,
  });

  assert.equal(failed.input, "next message");
  assert.equal(failed.error, "timeout");
  assert.deepEqual(failed.messages, []);
});

test("product previews survive a reload and preserve the connected model", () => {
  const ready = chatSessionReducer(createInitialChatSessionState(), { type: "modelStatusLoaded", modelName: "Qwen" });
  const productAction = {
    status: "preview" as const,
    draft: {
      id: "draft", name: "Notebook", url: "https://example.se", store: "example",
      targetPrice: 20, currency: "SEK", quantity: 1, unit: "item", unitPrice: 20,
    },
  };
  const replied = chatSessionReducer(ready, {
    type: "sendSucceeded",
    response: { conversationId: "chat", content: "Create", productAction, telemetry: null },
  });
  assert.equal(replied.conversationId, "chat");
  assert.equal(replied.modelName, "Qwen");
  assert.equal(replied.messages.at(-1)?.content, "Create");
  assert.deepEqual(replied.messages.at(-1)?.productAction, productAction);
  const loaded = chatSessionReducer(ready, {
    type: "conversationLoaded", conversationId: "chat", messages: replied.messages,
  });
  assert.equal(loaded.messages.at(-1)?.content, "Create");
  assert.deepEqual(loaded.messages.at(-1)?.productAction, productAction);
});
