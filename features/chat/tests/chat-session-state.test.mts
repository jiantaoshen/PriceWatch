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

test("a successful turn appends the assistant reply after the user's message", () => {
  const thinking = chatSessionReducer(createInitialChatSessionState(), { type: "sendStarted", userMessage });
  const replied = chatSessionReducer(thinking, {
    type: "sendSucceeded",
    response: { conversationId: "conversation-1", content: "Hello" },
  });
  assert.equal(replied.conversationId, "conversation-1");
  assert.equal(replied.chatState, "idle");
  assert.deepEqual(replied.messages, [userMessage, { role: "assistant", content: "Hello" }]);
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

test("product previews survive a reload", () => {
  const ready = createInitialChatSessionState();
  const productAction = {
    status: "preview" as const,
    draft: {
      id: "draft", name: "Notebook", url: "https://example.se", store: "example",
      targetPrice: 20, currency: "SEK",
    },
  };
  const replied = chatSessionReducer(ready, {
    type: "sendSucceeded",
    response: { conversationId: "chat", content: "Create", productAction },
  });
  assert.equal(replied.conversationId, "chat");
  assert.equal(replied.messages.at(-1)?.content, "Create");
  assert.deepEqual(replied.messages.at(-1)?.productAction, productAction);
  const loaded = chatSessionReducer(ready, {
    type: "conversationLoaded", conversationId: "chat", messages: replied.messages,
  });
  assert.equal(loaded.messages.at(-1)?.content, "Create");
  assert.deepEqual(loaded.messages.at(-1)?.productAction, productAction);
});
