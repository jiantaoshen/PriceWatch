# Async / State Regression Matrix

This matrix maps the highest-risk invariants to automated tests. It is intentionally scenario-oriented rather than counting tests.

| Risk scenario | Expected invariant | Automated coverage |
| --- | --- | --- |
| Double-send single-flight | A second text execute cannot preempt or append while an LLM turn owns the transport | `components/chat/tests/chatTurnTransportController.test.mts` — `a second text execution cannot preempt an active LLM turn` |
| Reset while LLM | Reset aborts transport; a late response is ignored; reducer returns to clean idle state | `chatTurnTransportController.test.mts` — stale completion test; `chatSessionState.test.mts` — reset while thinking |
| Model data missing from a reply | The new reply has no model label in state; earlier replies retain their original model names | `chatSessionState.test.mts` — text reply model name |
| Context truncation | Context contains only complete persisted turns; never starts with orphan assistant | `backend/AiAvatar.Backend.Tests/ConversationHistoryReaderTests.cs` |
| Same-conversation concurrent turns | Second turn waits until first commits, then reads history including first turn | `backend/AiAvatar.Backend.Tests/ChatTurnServiceConcurrencyTests.cs` and `ConversationTurnGateTests.cs` |

## Review rule

A future refactor is not considered safe merely because the total test count increases. The scenarios above are architecture invariants and must remain covered by deterministic regression tests.
