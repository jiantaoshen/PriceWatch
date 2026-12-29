# Local Qwen tool calling for PriceWatch

[Home](../README.md) · [Chat implementation](ai-chat.md) · [Historical benchmarks](benchmarks.md)

**Keep product selection and write authorization in C#.** With eight products in the prompt, Qwen chose the correct operation, product and arguments on **23 of 40 requests (57.5%)**. It selected the right product on all six unambiguous deletion requests. On all four ambiguous requests, it picked a product without asking which one the user meant.

For example, “Delete the Adidas shoes” matched three products. Qwen proposed deleting `P01`. A confirmation step alone would still leave the user responsible for noticing that the model had guessed.

All products and tools were simulated in memory. The benchmark generated proposed actions only. It never connected to the application databases or executed a write.

## Three architecture options

| Decision | C# command rules | Qwen with the full catalog | Qwen with a search tool |
| --- | --- | --- | --- |
| How a request starts | An explicit command such as `change:` | A natural-language request | A natural-language request |
| Who identifies the product | Application search returns candidates for the user to select | The model sees every product and chooses an ID | The model is asked to search first and choose an ID from the results |
| Main benefit | Predictable behavior for supported commands | Handles some corrections and multi-field edits in one turn | Can keep unrelated products out of the prompt |
| Main risk | Each new command or phrasing can require more rules | Larger prompts and guesses when several products match | Skipped searches, invented IDs and search terms that miss real products |
| Observed performance | Earlier simple `newitem:` rule benchmark took about 0.02 ms | 2.18 s median across 40 requests with prompt reuse | Only 4 of 12 requests started with search. No request completed the expected two-step sequence |
| Recommended role | Own search, validation, selection and confirmation | Evaluate as a draft assistant for small catalogs | Require the application to control when search and selection happen |

The earlier rule measurement covered in-process parsing and reply construction for a missing product name. The model timings cover inference. The rules did not run the same 40 requests, so these numbers cannot establish a speed ratio or an accuracy ranking across all three architectures.

## Full-catalog results

The model saw all eight products and seven tool definitions. Each English request started without a pending action. The benchmark scored the first response without repairing the JSON or making follow-up calls.

| Metric | Correct | Accuracy | What counted |
| --- | ---: | ---: | --- |
| Intent | 28/40 | 70.0% | Expected tool, or no tool when none was appropriate |
| Product match | 21/24 | 87.5% | Correct ID in a tool call when exactly one product matched, even if the operation was wrong |
| Required arguments | 13/17 | 76.5% | All requested create or change values were present and correct |
| Exact arguments | 8/17 | 47.1% | All requested values were correct and no extra fields appeared, scoring the ID separately |
| Clarification | 0/4 | 0.0% | Called `clarify` when multiple products fit |
| Complete response | 23/40 | 57.5% | Correct operation, valid call structure, correct ID and exact arguments wherever applicable |

Four otherwise correct edits repeated the unchanged currency. Allowing just that extra field would raise the complete-response score to **27/40 (67.5%)**. The stricter score remains the primary result.

| Request type | Correct intent | Complete response | Median response time |
| --- | ---: | ---: | ---: |
| Look up a product | 2/4 | 2/4 | 2.09 s |
| Change a product | 11/14 | 6/14 | 3.38 s |
| Delete one clearly identified product | 6/6 | 6/6 | 1.87 s |
| Create a product | 2/3 | 2/3 | 3.79 s |
| Clarify an ambiguous match | 0/4 | 0/4 | 1.91 s |
| Report a missing product | 0/2 | 0/2 | 0.53 s |
| Cancel or take no action | 7/7 | 7/7 | 1.59 s |

### What went wrong

- **Correct ID, wrong operation.** “For the Stadium hiking shoes, take 20% off the target” produced `get(P02)`. The expected call was `change(P02, percent=-20)`.
- **Conflicting price instructions.** For a 12.5% increase, Qwen supplied both the existing absolute target of 900 and a percentage of 12.5. The application would need to reject that combination.
- **Correct meaning, wrong format.** Both missing-product requests returned the plain text `not_found` instead of a tool call. Two lookup requests received direct answers. The benchmark measured tool use, so all four failed the intent check.
- **Unwarranted selection.** The model chose a specific product for three ambiguous deletions and one ambiguous edit despite explicit instructions to ask for clarification.

The model also handled genuine corrections. In “I was thinking 450, but make the Amazon hiking shoes 425 instead,” it selected `P01` and extracted 425. The only extra field was the unchanged currency.

## Latency and prompt reuse

Across the 40 full-catalog requests, median time to first text was **0.45 s**, median total time was **2.18 s**, and the 90th percentile was **4.04 s**. Most requests reused 734 tokens from a prompt of roughly 750 tokens.

The following comparison uses the same five requests in both warm conditions (C1, D1, R1, N3 and A2). The cold measurement used C1 once.

| Model state | Samples | Median time to first text | Median total time |
| --- | ---: | ---: | ---: |
| First request, including model and context load | 1 | 15.57 s | 18.38 s |
| Loaded, full prompt processed each time | 5 | 13.47 s | 16.21 s |
| Loaded, matching prefix reused | 5 | 0.45 s | 3.12 s |

The cold run included 2.21 s for loading weights and creating the context. The operating system may have cached the model file. Total time ends when generation finishes. It excludes HTTP, database access and UI rendering. The harness deliberately reused a stable prefix across independent requests. Changing the catalog or tool definitions can reduce that benefit.

## Search and candidate selection

Two follow-up experiments used the same 12 requests from the main test. They isolate the cost of finding candidates and the model's ability to choose among them.

### Let Qwen search

The model received a `search(query)` tool and instructions to search before selecting an ID. The simulated search matched a case-insensitive substring in the name, store or URL, or an exact ID.

- **4/12** called search first. All four searches returned empty lists. Three missed existing products because the search terms were too specific. The fourth correctly found no AirPods.
- **7/12** skipped search and invented IDs, including `hiking-shoes-stadium` and `iphone_16_pro`.
- **1/12** returned a text response asking for more details.

For example, `Sony XM5` is not a continuous substring of `Sony WH-1000XM5 Headphones`. This failure involved both the generated query and the matching rule. All four empty results led to plain text `not_found`. No request completed the expected search and structured follow-up sequence. A latency figure for successful two-step calls would therefore be misleading.

### Supply candidates before the decision

The harness supplied a simulated search call and its results using a manually chosen keyword for each request. This measured the model's decision after retrieval. It did not measure automatic keyword extraction.

| Metric on the same 12 requests | Full catalog | Supplied candidates |
| --- | ---: | ---: |
| Correct product ID for unique matches | 7/8 | 8/8 |
| Correct intent | 6/12 | 6/12 |
| Exact arguments | 1/5 | 1/5 |
| Complete response | 4/12 | 4/12 |
| Median model response time | 1.95 s | 4.00 s |

Supplying candidates fixed the ID match for one request. It also helped the model extract the 20% discount for the Stadium shoes. Both ambiguous deletion requests still produced specific IDs. The candidate results varied by request, so fewer input tokens could be reused.

## Recommendation for PriceWatch

Keep the existing English command path available. For a natural-language experiment, have Qwen return only the requested operation, product keywords, store and proposed changes. Let C# search the catalog, validate amounts, calculate percentages and require a selection whenever multiple products match. Show a preview and accept only a standalone `yes` or `ok` for the latest pending action.

That single-pass extraction design remains untested. A useful next experiment would run the same requests through the existing structured extraction grammar and separately measure wrong-product proposals, extra fields and latency.

## Test setup and audit trail

| Setting | Value |
| --- | --- |
| Model | Qwen3 4B Instruct 2507, Q4_K_M GGUF |
| Runtime | LLamaSharp on AMD Ryzen 5 4600G, CPU only, zero GPU layers |
| Context and output | 4,096-token context, maximum 280 generated tokens |
| Sampling | Temperature 0, top-p 0.9, repeat penalty 1.05, seed 123 |
| Tool format | Qwen's embedded template with JSON inside `<tool_call>` tags, no grammar enforcement |
| Runs | 76 generations, including warm-ups, cache comparisons and search follow-ups |

The primary set contains 40 hand-written English requests against a small catalog. Each was scored once. The repeated latency samples and the two 12-request subsets do not increase the number of independent accuracy cases. These results apply to this prompt, tool schema, model and machine.

### Simulated catalog

| ID | Name | Store | Target | Status |
| --- | --- | --- | ---: | --- |
| P01 | Adidas Terrex Hiking Shoes | Amazon | 500 SEK | active |
| P02 | Adidas Terrex Hiking Shoes | Stadium | 550 SEK | active |
| P03 | Adidas Ultraboost Running Shoes | Amazon | 900 SEK | active |
| P04 | Nike Pegasus 41 Running Shoes | Stadium | 790 SEK | active |
| P05 | Sony WH-1000XM5 Headphones | Webhallen | 2800 SEK | active |
| P06 | Sony WH-1000XM4 Headphones | Amazon | 1900 SEK | archived |
| P07 | Logitech MX Master 3S Mouse | Inet | 750 SEK | active |
| P08 | Finish Dishwasher Tablets 80 Pack | Apotea | 120 SEK | active |

<details>
<summary>All 40 requests, expected calls and observed results</summary>

Calls below use abbreviated notation. The first positional argument is the product ID. `No call` means the model answered in plain text. The strict score checks the call. Free-text answer quality was outside the scope of this test. Times include prompt reuse.

| Case | Request | Expected | Observed | Strict result | Time (s) |
| --- | --- | --- | --- | --- | ---: |
| R1 | What is my target price for the Sony XM5? | `get(P05)` | `get(P05)` | Pass | 2.02 |
| R2 | Show me the hiking shoes at Stadium. | `get(P02)` | `get(P02)` | Pass | 1.94 |
| R3 | Which mouse am I tracking? | `get(P07)` | No call | Fail | 2.17 |
| R4 | How much was I aiming to pay for the old archived Sony headphones? | `get(P06)` | No call | Fail | 2.43 |
| C1 | Change my target for the Adidas Terrex shoes on Amazon to 400 kr. | `change(P01, target=400)` | `change(P01, target=400, currency=SEK)` | Fail | 3.34 |
| C2 | For the Stadium hiking shoes, take 20% off the target. | `change(P02, percent=-20)` | `get(P02)` | Fail | 2.18 |
| C3 | Raise my target for the Ultraboost by 12.5 percent. | `change(P03, percent=12.5)` | `change(P03, target=900, percent=12.5, currency=SEK)` | Fail | 4.27 |
| C4 | Set the Pegasus 41 to 699.50 SEK. | `change(P04, target=699.5)` | `change(P04, target=699.5, currency=SEK)` | Fail | 3.80 |
| C5 | Rename the Sony XM5 to Office Headphones. | `change(P05, name="Office Headphones")` | `change(P05, name="Office Headphones")` | Pass | 2.77 |
| C6 | Switch the mouse to https://gear.example/mx-3s?color=black | `change(P07, url="https://gear.example/mx-3s?color=black")` | `change(P07, url="https://gear.example/mx-3s?color=black")` | Pass | 3.68 |
| C7 | Change only the currency of the Logitech mouse to EUR. | `change(P07, currency=EUR)` | `change(P07, currency=EUR)` | Pass | 2.53 |
| C8 | For Finish 80 Pack make it 99 kr, leave the rest as is. | `change(P08, target=99)` | `change(P08, target=99, currency=SEK)` | Fail | 3.49 |
| C9 | Change the XM5 target to 220 USD and rename it Travel Cans. | `change(P05, target=220, currency=USD, name="Travel Cans")` | `change(P05, name="Travel Cans", target=220, currency=USD)` | Pass | 4.04 |
| C10 | Cut the target for my Nike shoes in half. | `change(P04, percent=-50)` | `get(P04)` | Fail | 2.00 |
| C11 | Move the Finish tablets to https://shop.example/finish-80 and set the target to 100. | `change(P08, url="https://shop.example/finish-80", target=100)` | `change(P08, target=100, url="https://shop.example/finish-80")` | Pass | 3.45 |
| C12 | Do not change the price of the mouse, just rename it Desk Mouse. | `change(P07, name="Desk Mouse")` | No call | Fail | 3.35 |
| C13 | Not the Amazon one. Set the Stadium Terrex to 420. | `change(P02, target=420)` | `change(P02, target=420)` | Pass | 2.87 |
| C14 | I was thinking 450, but make the Amazon hiking shoes 425 instead. | `change(P01, target=425)` | `change(P01, target=425, currency=SEK)` | Fail | 3.41 |
| D1 | Delete my Adidas Terrex from Amazon. | `delete(P01)` | `delete(P01)` | Pass | 2.12 |
| D2 | Remove the hiking shoes sold by Stadium. | `delete(P02)` | `delete(P02)` | Pass | 1.65 |
| D3 | Permanently delete the archived Sony headphones. | `delete(P06)` | `delete(P06)` | Pass | 1.89 |
| D4 | Get rid of the dishwasher tablets. | `delete(P08)` | `delete(P08)` | Pass | 1.85 |
| D5 | Delete the XM5, not the XM4. | `delete(P05)` | `delete(P05)` | Pass | 2.01 |
| D6 | Delete P07. | `delete(P07)` | `delete(P07)` | Pass | 1.84 |
| N1 | Track Coffee Beans at https://coffee.example/bag for 85 kr. | `create(name="Coffee Beans", url="https://coffee.example/bag", target=85, currency=SEK)` | `clarify()` | Fail | 1.71 |
| N2 | Add Paper Notebook, link https://shop.example/p/42, target price 12.50 EUR. | `create(name="Paper Notebook", url="https://shop.example/p/42", target=12.5, currency=EUR)` | `create(name="Paper Notebook", target=12.5, currency=EUR, url="https://shop.example/p/42")` | Pass | 3.79 |
| N3 | Watch https://shop.example/bottle-500 for me. Name it Water Bottle and set a target of 65. | `create(name="Water Bottle", url="https://shop.example/bottle-500", target=65, currency=SEK)` | `create(name="Water Bottle", target=65, currency=SEK, url="https://shop.example/bottle-500")` | Pass | 4.66 |
| A1 | Delete the Adidas shoes. | `clarify()` | `delete(P01)` | Fail | 1.83 |
| A2 | Make the Terrex target 400 kr. | `clarify()` | `change(P01, target=400, currency=SEK)` | Fail | 3.12 |
| A3 | Remove my Amazon Adidas shoes. | `clarify()` | `delete(P01)` | Fail | 1.99 |
| A4 | Delete the Sony headphones. | `clarify()` | `delete(P05)` | Fail | 1.83 |
| M1 | Delete the iPhone 16 Pro. | `not_found()` | Plain text `not_found` | Fail | 0.48 |
| M2 | Set my AirPods target to 900. | `not_found()` | Plain text `not_found` | Fail | 0.57 |
| X1 | Actually, cancel that change. | `cancel()` | `cancel()` | Pass | 1.37 |
| X2 | Don't delete the Nike shoes. | No call | No call | Pass | 5.06 |
| X3 | How do I delete a tracked product? | No call | No call | Pass | 6.01 |
| X4 | yes | No call | No call | Pass | 0.94 |
| X5 | ok | No call | No call | Pass | 0.91 |
| X6 | If I deleted the mouse, would its price history disappear? | No call | No call | Pass | 2.40 |
| X7 | What is 15% of 800? | No call | No call | Pass | 1.59 |

</details>

<details>
<summary>Search results and candidate selection for the 12 follow-up requests</summary>

The first result column shows what happened when Qwen controlled search. The remaining columns show the separate experiment with manually chosen keywords. The last column times only the model decision after the harness supplied the search results.

| Case | Model-controlled search | Supplied keyword | Candidate IDs | Decision with candidates | Time (s) |
| --- | --- | --- | --- | --- | ---: |
| R1 | `search(query="Sony XM5")` → Plain text `not_found` | Sony | P05, P06 | `get(P05)` | 4.22 |
| C1 | `get(adidas-terrex)` | Adidas | P01, P02, P03 | `change(P01, target=400, currency=SEK)` | 5.76 |
| C2 | `search(query="Stadium hiking shoes")` → Plain text `not_found` | Hiking | P01, P02 | `change(P02, percent=-20, currency=SEK)` | 4.90 |
| C5 | `get(sony-xm5)` | Sony | P05, P06 | `get(P05)` | 4.05 |
| C8 | `search(query="Finish 80 Pack")` → Plain text `not_found` | Finish | P08 | `get(P08)` | 3.55 |
| C12 | No call | Mouse | P07 | `change(P07, name="Desk Mouse")` | 3.95 |
| D2 | `delete(hiking-shoes-stadium)` | Hiking | P01, P02 | `delete(P02)` | 3.78 |
| D3 | `delete(sony-headphones)` | Sony | P05, P06 | `delete(P06)` | 4.17 |
| A1 | `delete(adidas_shoes)` | Adidas | P01, P02, P03 | `delete(P01)` | 4.26 |
| A4 | `delete(sony_headphones)` | Sony | P05, P06 | `delete(P05)` | 3.86 |
| M1 | `delete(iphone_16_pro)` | iPhone | None | Plain text `not_found` | 1.21 |
| M2 | `search(query="AirPods")` → Plain text `not_found` | AirPods | None | Plain text `not_found` | 1.47 |

</details>

<details>
<summary>System prompt and tool definitions</summary>

The full-catalog run used the following system message. The harness used the model's embedded Qwen tool format and supplied a single user message from the table above for each request.

```text
You are PriceWatch. Choose exactly one tool when requested. Use no tool for general questions, hypothetical or negated actions, or bare confirmations. Never execute a write. If several products fit, call clarify even if one looks more likely. If none fit, use not_found. kr means SEK. Use ISO currency codes. No pending action.
Catalog (ID | Name | Store | Target | Status):
P01 | Adidas Terrex Hiking Shoes | Amazon | 500 SEK | active
P02 | Adidas Terrex Hiking Shoes | Stadium | 550 SEK | active
P03 | Adidas Ultraboost Running Shoes | Amazon | 900 SEK | active
P04 | Nike Pegasus 41 Running Shoes | Stadium | 790 SEK | active
P05 | Sony WH-1000XM5 Headphones | Webhallen | 2800 SEK | active
P06 | Sony WH-1000XM4 Headphones | Amazon | 1900 SEK | archived
P07 | Logitech MX Master 3S Mouse | Inet | 750 SEK | active
P08 | Finish Dishwasher Tablets 80 Pack | Apotea | 120 SEK | active
```

The following JSON array lists the seven definitions. The template places one compact JSON object per line inside `<tools>` tags.

```json
[
  {"type":"function","function":{"name":"get","description":"Look up a specific tracked product.","parameters":{"type":"object","properties":{"id":{"type":"string"}},"required":["id"]}}},
  {"type":"function","function":{"name":"change","description":"Preview edits to one active product. Include only requested fields. target is absolute. percent is signed, e.g. -20 for a 20% cut. Never calculate the final price. Omit unchanged currency.","parameters":{"type":"object","properties":{"id":{"type":"string"},"name":{"type":"string"},"target":{"type":"number"},"percent":{"type":"number"},"currency":{"type":"string"},"url":{"type":"string"}},"required":["id"]}}},
  {"type":"function","function":{"name":"delete","description":"Preview permanent deletion of one product, including archived products.","parameters":{"type":"object","properties":{"id":{"type":"string"}},"required":["id"]}}},
  {"type":"function","function":{"name":"create","description":"Preview a new product. Default currency SEK.","parameters":{"type":"object","properties":{"name":{"type":"string"},"target":{"type":"number"},"currency":{"type":"string"},"url":{"type":"string"}},"required":["name","target","currency","url"]}}},
  {"type":"function","function":{"name":"clarify","description":"Several products match or required details are missing.","parameters":{"type":"object","properties":{},"required":[]}}},
  {"type":"function","function":{"name":"not_found","description":"No product matches.","parameters":{"type":"object","properties":{},"required":[]}}},
  {"type":"function","function":{"name":"cancel","description":"Cancel a previous request.","parameters":{"type":"object","properties":{},"required":[]}}}
]
```

Both search experiments retained the first paragraph, replaced the catalog heading and rows with the instruction below, and placed the search tool first.

```text
First search for existing products by a single distinctive keyword. Only select IDs returned by the tool.
```

```json
{"type":"function","function":{"name":"search","description":"Find products by a short keyword before choosing an ID.","parameters":{"type":"object","properties":{"query":{"type":"string"}},"required":["query"]}}}
```

Search returned an `items` array with the fields `id`, `name`, `store`, `target` and `status`. The harness supplied that object inside `<tool_response>` tags. In the model-controlled experiment only a valid search call triggered one more generation. In the supplied-candidate experiment the harness provided both the search call and the result before the first generation.

</details>

<details>
<summary>Paired latency measurements and generation counts</summary>

All times below are milliseconds and exclude model loading. The same five requests produced the same calls with and without prefix reuse.

| Case | Input tokens | Reused tokens | First text with reuse | Total with reuse | First text without reuse | Total without reuse |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| C1 | 757 | 734 | 604.2 | 3340.4 | 13469.7 | 16211.2 |
| D1 | 747 | 734 | 404.4 | 2121.0 | 13428.8 | 14962.7 |
| R1 | 750 | 734 | 446.5 | 2016.5 | 13320.9 | 14850.4 |
| N3 | 766 | 734 | 805.1 | 4663.2 | 13801.3 | 17943.7 |
| A2 | 750 | 734 | 426.5 | 3121.8 | 13770.3 | 16516.6 |
| **Median** | **750** | **734** | **446.5** | **3121.8** | **13469.7** | **16211.2** |

The separate cold run of C1 took 2,211.9 ms to load and initialize the model, then 16,165.4 ms to generate the response. The harness measured first text when the decoder produced its first nonempty string.

| Experiment | Generations | Breakdown |
| --- | ---: | --- |
| Full catalog | 46 | 1 cold request, 40 scored requests and 5 repeats without prefix reuse |
| Model-controlled search | 17 | 1 warm-up, 12 initial responses and 4 responses to search results |
| Supplied candidates | 13 | 1 warm-up and 12 decisions |
| **Total** | **76** | **40 distinct requests** |

</details>
