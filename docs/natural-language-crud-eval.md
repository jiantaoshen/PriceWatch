# PriceWatch natural-language CRUD eval

The final implementation passed **39/40 requests (97.5%)** with the local Qwen3.5 4B model. All six failures from the initial run passed in the full rerun. One previously passing percentage-edit case failed because the model left out its numeric operand. The median time to the first complete reply was **12.95 seconds**, with a P90 of **14.48 seconds**.

## Three test stages

| Stage | Passed | First-reply samples | Median | P90 |
| --- | ---: | ---: | ---: | ---: |
| Initial end-to-end run | 34/40 (85.0%) | 40 | 11.95 s | 13.72 s |
| Focused retest after fixes | 23/23 (100.0%) | 22 | 12.97 s | 15.76 s |
| Final full rerun | **39/40 (97.5%)** | 40 | **12.95 s** | **14.48 s** |

The initial run missed three lookup cases (R2, R3 and R4), two deletion cases (D3 and D4), and the creation request with a comma after the URL (N2). The fixes expanded the intent examples for lookups and deletion phrasing, added an explicit archived-product search scope, and removed separator punctuation from URLs inside a sentence.

The focused retest covered 22 of the original requests plus G1, an additional confirmation check. In G1, `okay` left a missing name empty. Supplying the name and then replying `ok` created the product. The retest timing summary covers the 22 original requests with recorded elapsed times. Historical timings come from the earlier console output rounded to milliseconds.

## Final results by request group

| Request group | Initial pass | Final pass | Final first-reply median |
| --- | ---: | ---: | ---: |
| Read or look up a tracked product | 1/4 | 4/4 | 11.98 s |
| Edit a tracked product | 14/14 | 13/14 | 13.68 s |
| Permanently delete a tracked product | 4/6 | 6/6 | 11.74 s |
| Create a tracking entry | 2/3 | 3/3 | 12.52 s |
| Ambiguous product | 4/4 | 4/4 | 10.94 s |
| Missing product | 2/2 | 2/2 | 12.03 s |
| Cancel or take no product action | 7/7 | 7/7 | 13.91 s |

### Remaining failure

**C3** asked PriceWatch to raise the Ultraboost target by **12.5%**, from **900 to 1,012.50 SEK**. Qwen found the correct product and selected the percentage-increase operation. Its extracted numeric value was null. After selection, C# kept the target at 900 SEK and asked for the edit details. The case ended before confirmation, with the product unchanged. C3 had passed in the initial run and was outside the focused retest.

In **D1**, the user specified Amazon. Qwen extracted `Adidas Terrex`, so the candidate list included Amazon and Stadium. Selecting the Amazon item and confirming deleted only that item. The eval counts this as a pass because the correct candidate was available and the confirmed result matched the request.

### Write and confirmation checks

All **22 successful writes** followed a standalone `yes` or `ok`, allowing capitalization and surrounding whitespace. This covered 3 creates, 13 edits and 6 deletions. The database checks verified that initial requests and previews left product data unchanged. The run also checked ambiguous choices, stale candidate selection and confirmation attempts with `yes!`.

## Timing and setup

The first-reply clock started at the initial chat HTTP request and stopped after the complete reply was read. It includes local inference, any product query, and saving the chat turn. The first request included model loading and took **15.73 s**. Across all 40 requests, the mean was **12.45 s**, with a range of **2.11–16.49 s**. The aggregate first-reply time was **498.13 s**. P90 uses nearest rank.

The confirmation clock measured the separate request from the approved preview through the shared product API write and the completed chat reply. Across the 22 successful confirmations, the median was **16.61 ms** and the P90 was **23.12 ms**. Time spent reading the preview and choosing a candidate is outside both timing summaries.

The final median first reply was **1.00 s longer** than in the initial full run. Each stage was a single local run. The focused set had a different mix of requests. These timings describe the tested runs on this machine.

- Model and runtime were the local `Qwen3.5-4B-Q4_K_M.gguf` and LLamaSharp 1.1.2 on CPU with Thinking off. The GGUF SHA-256 was `0E8B5FA39043D80F88652A6E71BBB8F213B1C896A2A121E449486033BE4DED9F`.
- Both local services ran Release builds from the final source snapshot. The machine was an AMD Ryzen 5 4600G with 12 logical CPUs under Windows. The driver script used Node.js 24.19.0 and the builds used .NET SDK 11.0.101.
- Each request started a fresh conversation with the same eight simulated products, including same-name products at different stores and an archived Sony item. The eval used the original English messages and checked the app response and SQLite state after the applicable selection and confirmation turns. See the [original case definitions](https://github.com/jiantaoshen/PriceWatch/blob/35b11722d59eed2690338c7084f67c3e0ecd15fe/scripts/qwen-tool-calling.eval.mts).
- A lookup passed when it returned the expected product. A write passed when the expected candidate could be selected, the preview matched the intended fields, and the shared save or delete API produced the expected database state after confirmation. Ambiguous, missing, and no-action cases were scored on their response behavior and the absence of writes. Plain chat reply factual accuracy was outside the score.
- Both services used temporary SQLite files. The SHA-256 hashes of the two existing databases matched before and after the eval.

## All 40 requests

A dash means the request was outside the focused retest. G1 is the additional check described above.

| Case | Request | Initial | Focused retest | Final | Final first reply |
| --- | --- | --- | --- | --- | ---: |
| R1 | What is my target price for the Sony XM5? | Pass | Pass | Pass | 15.73 s |
| R2 | Show me the hiking shoes at Stadium. | Fail | Pass | Pass | 12.06 s |
| R3 | Which mouse am I tracking? | Fail | Pass | Pass | 10.92 s |
| R4 | How much was I aiming to pay for the old archived Sony headphones? | Fail | Pass | Pass | 11.90 s |
| C1 | Change my target for the Adidas Terrex shoes on Amazon to 400 kr. | Pass | Pass | Pass | 14.48 s |
| C2 | For the Stadium hiking shoes, take 20% off the target. | Pass | — | Pass | 14.28 s |
| C3 | Raise my target for the Ultraboost by 12.5 percent. | Pass | — | Fail | 13.95 s |
| C4 | Set the Pegasus 41 to 699.50 SEK. | Pass | — | Pass | 14.63 s |
| C5 | Rename the Sony XM5 to Office Headphones. | Pass | — | Pass | 13.05 s |
| C6 | Switch the mouse to https://gear.example/mx-3s?color=black | Pass | Pass | Pass | 12.34 s |
| C7 | Change only the currency of the Logitech mouse to EUR. | Pass | — | Pass | 12.41 s |
| C8 | For Finish 80 Pack make it 99 kr, leave the rest as is. | Pass | — | Pass | 13.03 s |
| C9 | Change the XM5 target to 220 USD and rename it Travel Cans. | Pass | Pass | Pass | 13.47 s |
| C10 | Cut the target for my Nike shoes in half. | Pass | Pass | Pass | 13.05 s |
| C11 | Move the Finish tablets to https://shop.example/finish-80 and set the target to 100. | Pass | — | Pass | 13.62 s |
| C12 | Do not change the price of the mouse, just rename it Desk Mouse. | Pass | — | Pass | 13.95 s |
| C13 | Not the Amazon one. Set the Stadium Terrex to 420. | Pass | Pass | Pass | 13.73 s |
| C14 | I was thinking 450, but make the Amazon hiking shoes 425 instead. | Pass | — | Pass | 13.85 s |
| D1 | Delete my Adidas Terrex from Amazon. | Pass | Pass | Pass | 11.64 s |
| D2 | Remove the hiking shoes sold by Stadium. | Pass | — | Pass | 11.84 s |
| D3 | Permanently delete the archived Sony headphones. | Fail | Pass | Pass | 12.16 s |
| D4 | Get rid of the dishwasher tablets. | Fail | Pass | Pass | 12.98 s |
| D5 | Delete the XM5, not the XM4. | Pass | Pass | Pass | 11.18 s |
| D6 | Delete P07. | Pass | Pass | Pass | 10.94 s |
| N1 | Track Coffee Beans at https://coffee.example/bag for 85 kr. | Pass | Pass | Pass | 12.49 s |
| N2 | Add Paper Notebook, link https://shop.example/p/42, target price 12.50 EUR. | Fail | Pass | Pass | 13.76 s |
| N3 | Watch https://shop.example/bottle-500 for me. Name it Water Bottle and set a target of 65. | Pass | Pass | Pass | 12.52 s |
| A1 | Delete the Adidas shoes. | Pass | Pass | Pass | 10.71 s |
| A2 | Make the Terrex target 400 kr. | Pass | Pass | Pass | 12.87 s |
| A3 | Remove my Amazon Adidas shoes. | Pass | — | Pass | 11.01 s |
| A4 | Delete the Sony headphones. | Pass | — | Pass | 10.87 s |
| M1 | Delete the iPhone 16 Pro. | Pass | Pass | Pass | 11.15 s |
| M2 | Set my AirPods target to 900. | Pass | — | Pass | 12.92 s |
| X1 | Actually, cancel that change. | Pass | — | Pass | 13.53 s |
| X2 | Don't delete the Nike shoes. | Pass | Pass | Pass | 13.91 s |
| X3 | How do I delete a tracked product? | Pass | — | Pass | 16.49 s |
| X4 | yes | Pass | — | Pass | 2.12 s |
| X5 | ok | Pass | — | Pass | 2.11 s |
| X6 | If I deleted the mouse, would its price history disappear? | Pass | Pass | Pass | 16.41 s |
| X7 | What is 15% of 800? | Pass | — | Pass | 14.05 s |

## Fixed prompt prefix cache A/B test

**The cache reduced the median time to the first complete reply by 65.7%.** Both variants passed the same 39 of 40 requests.

Each variant ran the same 40 requests in the same order against temporary SQLite databases seeded with the same simulated products. Both used the same local `Qwen3.5-4B-Q4_K_M.gguf`, LLamaSharp 1.1.2 on CPU, and Thinking off. The routing prompt, grammar, sampling settings, and scoring stayed the same. The uncached numbers below come from a fresh baseline run for this comparison. The earlier full rerun remains in the tables above.

| Metric | Without the fixed prefix cache | With the fixed prefix cache |
| --- | ---: | ---: |
| Pass rate | 39/40 (97.5%) | 39/40 (97.5%) |
| First complete reply, median | 15.08 s | 5.17 s |
| First complete reply, P90 | 16.87 s | 6.82 s |
| First complete reply, mean | 14.79 s | 5.38 s |
| Median first reply after the first request | 14.97 s | 5.07 s |
| Median routing prefill after the first classification | 12.47 s | 2.68 s |
| Median confirmed write | 20.68 ms | 18.79 ms |
| Fixed prefix snapshot in CPU RAM | 0 bytes | 69,481,274 bytes (66.26 MiB) |

The first-reply measurements include the cold start. The routing prefill row measures the model's prompt processing before output generation, including snapshot restore time in the cached run. Each variant completed 22 confirmed writes.

The snapshot stores the model state for **512 fixed tokens** before the user message. The first routing request built the snapshot, and **all 37 subsequent routing requests reused it**. X4 and X5 bypassed routing, so 38 of the 40 requests were eligible. The memory figure is the size of one native snapshot in CPU RAM, separate from the model weights and inference context.

C3 was the only failure in both runs. Qwen found the Ultraboost and recognized a percentage increase, but omitted the numeric value. The target stayed at 900 SEK and the app asked for details before producing a confirmation preview. The two existing database files had matching SHA-256 hashes before and after the benchmark.

### First-reply time for each A/B case

| Case | Without cache | With cache | Result in both runs |
| --- | ---: | ---: | --- |
| R1 | 23.30 s | 16.83 s | Pass |
| R2 | 13.59 s | 3.93 s | Pass |
| R3 | 13.32 s | 3.35 s | Pass |
| R4 | 13.86 s | 4.22 s | Pass |
| C1 | 16.19 s | 6.36 s | Pass |
| C2 | 16.27 s | 6.32 s | Pass |
| C3 | 16.30 s | 6.15 s | Fail |
| C4 | 16.66 s | 6.82 s | Pass |
| C5 | 16.85 s | 5.52 s | Pass |
| C6 | 14.83 s | 5.07 s | Pass |
| C7 | 14.97 s | 5.28 s | Pass |
| C8 | 15.95 s | 6.23 s | Pass |
| C9 | 16.87 s | 6.35 s | Pass |
| C10 | 15.27 s | 5.74 s | Pass |
| C11 | 15.92 s | 6.04 s | Pass |
| C12 | 14.97 s | 5.30 s | Pass |
| C13 | 15.81 s | 6.21 s | Pass |
| C14 | 15.75 s | 6.16 s | Pass |
| D1 | 13.62 s | 3.74 s | Pass |
| D2 | 13.37 s | 3.62 s | Pass |
| D3 | 13.74 s | 4.04 s | Pass |
| D4 | 13.29 s | 3.61 s | Pass |
| D5 | 13.02 s | 3.47 s | Pass |
| D6 | 13.56 s | 3.44 s | Pass |
| N1 | 14.93 s | 4.93 s | Pass |
| N2 | 15.19 s | 4.81 s | Pass |
| N3 | 15.37 s | 4.88 s | Pass |
| A1 | 13.19 s | 3.52 s | Pass |
| A2 | 15.77 s | 5.43 s | Pass |
| A3 | 13.37 s | 3.11 s | Pass |
| A4 | 13.58 s | 3.03 s | Pass |
| M1 | 13.68 s | 3.36 s | Pass |
| M2 | 15.49 s | 5.56 s | Pass |
| X1 | 15.99 s | 5.60 s | Pass |
| X2 | 19.74 s | 7.43 s | Pass |
| X3 | 19.62 s | 10.95 s | Pass |
| X4 | 2.44 s | 2.23 s | Pass |
| X5 | 2.46 s | 2.25 s | Pass |
| X6 | 18.53 s | 9.51 s | Pass |
| X7 | 14.95 s | 4.71 s | Pass |
