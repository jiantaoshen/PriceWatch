import assert from "node:assert/strict";
import test from "node:test";

import {
  chatSessionReducer,
  createInitialChatSessionState,
} from "../hooks/chatSessionState.ts";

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
      decision: { speech: "Hello from the model" },
      telemetry: { model: " Qwen3:4b " },
    },
  });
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
      decision: { speech: "Hello without model metadata" },
    },
  });
  assert.equal(unnamed.modelName, null);
  assert.equal(unnamed.messages.at(-1)?.modelName, undefined);
  assert.equal(unnamed.messages[0]?.modelName, "Qwen3:4b");
});
