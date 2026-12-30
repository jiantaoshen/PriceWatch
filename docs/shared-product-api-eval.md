# PriceWatch eval for sharing the product page API

**Both routes produced the same results across the 40 tested scenarios.** The median confirmation took **22.46 ms** with the dedicated chat API and **22.53 ms** with the shared product page API. That is a **0.07 ms increase** in this run. The shared API was faster in two paired runs and slower in two, so this test shows no consistent speed change.

The gain is a shared HTTP write contract for the product page and chat. Both implementations already used the same SQLite mutation logic.

## What was compared

| Variant | Chat writes after confirmation |
| --- | --- |
| Dedicated | `POST /internal/chat/products` handled creates, edits and deletes. |
| Shared | `POST /api/mutations/save-item` handles creates and edits. `POST /api/mutations/delete-item` handles deletes. |

The dedicated variant was reconstructed in an isolated copy from the implementation immediately before the route change. Both Release builds used the same working source for command handling, search, data access and Qwen prompts. Updates and deletes retrieved the product ID from the read-only search in both variants.

The [Qwen tool-calling eval](qwen-tool-calling.md) scores model output against simulated tools. This separate eval submitted messages to both running local services over HTTP and verified the resulting SQLite records.

## Functional results

Each variant ran the same 40 scenarios four times using fresh temporary databases.

| Scenario group | Per run | Dedicated | Shared |
| --- | ---: | ---: | ---: |
| `newitem:` with complete or missing fields, cancellation and repeated confirmation | 10 | 40/40 | 40/40 |
| `change:` with candidate selection, absolute and percentage targets, name, currency, URL, cancellation and stale previews | 14 | 56/56 | 56/56 |
| `delete:` with active and archived products, multiple matches, cancellation, stale previews and related records | 10 | 40/40 | 40/40 |
| Access checks, read-only search, confirmation and replay checks, and product page compatibility | 6 | 24/24 | 24/24 |
| **Total** | **40** | **160/160** | **160/160** |

Checks covered the HTTP result, the selected product ID and the resulting database state. The deleted product's price history, best prices, scrape results and alerts were removed. The other product's records and the shared scrape run remained.

## Confirmation latency

Times are in milliseconds. Each sample starts when the eval sends a standalone `yes` or `ok` after a valid preview and ends when it reads the chat response. The timer includes both local HTTP services, the product transaction and saving the chat reply. Search, preview generation, model inference, service startup and warm-up are outside this timing.

| Operation | Samples per variant | Dedicated median | Shared median | Median change | Dedicated P90 | Shared P90 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Create | 80 | 22.93 | 23.14 | +0.21 | 25.85 | 26.37 |
| Update | 80 | 22.08 | 21.82 | -0.26 | 24.62 | 23.57 |
| Delete | 80 | 22.33 | 22.47 | +0.14 | 25.16 | 24.29 |
| All confirmations | 240 | 22.46 | 22.53 | +0.07 | 25.36 | 25.20 |

Each run warmed up with four confirmations per operation, then measured 20 new confirmations per operation. All 480 measured confirmations succeeded. P90 uses the nearest-rank method. The median change is shared minus dedicated.

| Run | Variant | Functional checks passed | Median (ms) | P90 (ms) |
| ---: | --- | ---: | ---: | ---: |
| 1 | Dedicated | 40/40 | 22.16 | 24.28 |
| 2 | Shared | 40/40 | 22.80 | 24.40 |
| 3 | Shared | 40/40 | 22.31 | 24.09 |
| 4 | Dedicated | 40/40 | 22.44 | 25.18 |
| 5 | Shared | 40/40 | 22.63 | 25.32 |
| 6 | Dedicated | 40/40 | 22.58 | 25.16 |
| 7 | Dedicated | 40/40 | 22.64 | 25.62 |
| 8 | Shared | 40/40 | 22.16 | 25.94 |

The shared-minus-dedicated differences in paired run medians were **+0.64, -0.13, +0.05, -0.48 ms**. The aggregate difference is smaller than the variation between runs. This was a sequential local workload on one Windows machine.

## Local Qwen check

Both variants also ran two checks with the same local Qwen3.5 4B Q4_K_M GGUF through LLamaSharp 1.1.2 on CPU with Thinking off. The natural-language query returned the same simulated Sony XM5 price of **2,790 SEK**. A follow-up draft edit reduced its target from **2,400 to 1,920 SEK**, and both variants saved the confirmed value.

| Variant | Cold natural-language lookup | Warm draft edit | Confirmed write |
| --- | ---: | ---: | ---: |
| Dedicated | 7.57 s | 7.13 s | 25.90 ms |
| Shared | 7.68 s | 7.28 s | 24.44 ms |

Each model check ran once per variant. Those timings show the scale of model inference relative to a confirmed write. They are outside the pooled latency results.

The eval ran on an AMD Ryzen 5 4600G with 12 logical CPUs and 31 GiB of RAM reported by Windows. It used the .NET SDK 11.0.101 and Node.js 24.19.0. SHA-256 checks confirmed both existing SQLite files had identical contents before and after the eval.
