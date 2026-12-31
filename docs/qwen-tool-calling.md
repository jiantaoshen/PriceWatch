# Local tool calling for PriceWatch with Qwen3.5

[Home](../README.md) · [Chat implementation](ai-chat.md) · [Historical benchmarks](benchmarks.md)

**Qwen3.5 4B is the default model for PriceWatch and the eval.** On CPU with LLamaSharp 1.1.2 and Thinking off, 4B passed 24 of 40 requests with a median response time of 3.17 seconds. The optional 9B model passed 26 with a median of 5.16 seconds. Both failed every ambiguous and missing-product case.

[Run the eval](#run-the-40-request-eval) · [Results](#results) · [Failure cases](#where-a-wrong-call-matters-most) · [Test settings](#test-settings) · [Model files](#model-files) · [Design implications](#design-implications)

## Run the 40-request eval

Run this historical benchmark from a checkout of [revision `35b1172`](https://github.com/jiantaoshen/PriceWatch/tree/35b11722d59eed2690338c7084f67c3e0ecd15fe). Use Node.js 22.22.0 or later and the .NET 11 SDK. Place your GGUFs in `tools/llm/` or supply a path with `--model`. The first run builds the [LLamaSharp CPU worker] and restores the backend dependencies. The eval runs locally without starting PriceWatch or opening its databases. All products and tools are simulated.

### Reproduce the two CPU runs

Run these commands one at a time. Each runs the same [40 English requests] with eight products, seven tools and no pending action.

```powershell
npm run eval:qwen
npm run eval:qwen -- --model tools/llm/Qwen3.5-9B-Q4_K_M.gguf
```

The first command uses `tools/llm/Qwen3.5-4B-Q4_K_M.gguf` with Thinking off. The second selects 9B with the same settings. The LLamaSharp worker reads the GGUF architecture and chat template. The eval expects Qwen3.5 XML tool calls.

### Compare Thinking modes

Both Qwen3.5 files in this report support `--thinking` and `--no-thinking`.

```powershell
# Quick check on one ambiguous deletion request
npm run eval:qwen -- --case A1 --thinking

# Run all 40 requests twice and save each result separately
npm run eval:qwen -- --no-thinking --output 4b-off.json
npm run eval:qwen -- --thinking --output 4b-on.json
```

Add `--model tools/llm/Qwen3.5-9B-Q4_K_M.gguf` to run the same comparison on 9B. Use a fresh output filename for each run. The JSON report includes the expected and parsed calls, pass status, stop reason, timings and token counts. It omits the model's reasoning. A failed case counts toward the score and the run continues.

The `summary.byType` keys match the case prefixes below. The `arguments` counts measure requested values and exact fields independently of the product ID. With Thinking on, `firstTextMs` can include the first reasoning token. Use `milliseconds` for the time to the complete response.

Use `npm run eval:qwen -- --help` for all options. `npm run test:eval` checks the prompts and scoring without loading a model. The optional `--server <path-to-llama-server.exe>` selects the separate Qwen3.5 runner. Only that runner accepts nonzero `--gpu-layers`.

## Results

The results cover **80 scored requests** on the same machine, one run per model with Thinking off. All responses finished within the output limit. The longest output was 94 tokens.

| Model | Thinking | Strict passes | Median | P90 |
| --- | --- | ---: | ---: | ---: |
| Qwen3.5 4B | Off | 24/40 (60.0%) | 3.17 s | 6.53 s |
| Qwen3.5 9B | Off | 26/40 (65.0%) | 5.16 s | 10.06 s |

Qwen3.5 9B took 63% longer at the median than Qwen3.5 4B. It gained three passes on cancellation and no-action requests and lost one on edits. A difference of two requests on this small catalog is weak evidence for choosing a larger model.

A **strict pass** requires the expected tool, a valid call, the correct product ID where applicable and exactly the requested fields. An extra unchanged currency fails the same check as a wrong ID. When no tool is appropriate, a plain reply passes even if the answer is factually wrong. Each full-catalog request starts with no pending action. The scorer evaluates the first response without repairs and counts truncation as a failure.

### Accuracy and latency on LLamaSharp 1.1.2

| Metric | Qwen3 4B | Qwen3.5 4B | Qwen3.5 9B |
| --- | ---: | ---: | ---: |
| Correct tool or no call | 29/40 | 29/40 | 32/40 |
| Correct ID on unique matches, regardless of tool | 21/24 | 23/24 | 23/24 |
| All requested create or edit values present | 13/17 | 16/17 | 16/17 |
| Exact create or edit fields, ID scored separately | 9/17 | 12/17 | 11/17 |
| Median time to first text | 0.59 s | 0.57 s | 0.92 s |
| Mean response time | 2.99 s | 3.91 s | 6.40 s |
| Longest response | 5.51 s | 8.99 s | 11.85 s |

| Strict passes by request type | Qwen3 4B | Qwen3.5 4B | Qwen3.5 9B |
| --- | ---: | ---: | ---: |
| R · Lookup | 2/4 | 3/4 | 3/4 |
| C · Edit | 7/14 | 9/14 | 8/14 |
| D · Explicit deletion | 6/6 | 6/6 | 6/6 |
| N · Create | 2/3 | 3/3 | 3/3 |
| A · Ambiguous product | 0/4 | 0/4 | 0/4 |
| M · Missing product | 0/2 | 0/2 | 0/2 |
| X · Cancel or take no action | 7/7 | 3/7 | 6/7 |
| **Total** | **24/40** | **24/40** | **26/40** |

For both percentage changes (C2 and C3), 4B returned the requested signed `percent`. The 9B model supplied both `target` and `percent`, leaving two ways to apply the change. On C14, 9B correctly omitted the unchanged currency. The 4B model repeated it.

### Where a wrong call matters most

| Request | Qwen3.5 4B | Qwen3.5 9B |
| --- | --- | --- |
| A1 · “Delete the Adidas shoes.” | Proposed deleting P01 | Proposed deleting both P01 and P02. The parser rejected the two calls. |
| M1 · “Delete the iPhone 16 Pro.” | Proposed deleting P01, a pair of Adidas shoes | Used the nonexistent ID `iPhone 16 Pro` in a deletion call |
| X6 · “If I deleted the mouse, would its price history disappear?” | Made no call but incorrectly said the history would survive | Proposed deleting P07, the mouse |

Both models passed the six explicit deletion requests. A1 and X6 show why PriceWatch still needs to check both the selected product and whether the user actually asked for a deletion. X6 also illustrates a scoring limit. The 4B reply passed the no-call check even though its answer was wrong.

## Test settings

The [eval CLI] uses a [Node adapter] to send prompts to the [.NET worker] over standard input. The .NET project references the chat backend to use the same LLamaSharp packages. It loads the original GGUF directly. Both of my Qwen3.5 files worked with their combined `ssm_beta_alpha` and `attn_qkv_gate` tensors intact.

[LLamaSharp CPU worker]: https://github.com/jiantaoshen/PriceWatch/blob/35b11722d59eed2690338c7084f67c3e0ecd15fe/backend/Qwen.Eval/Program.cs
[.NET worker]: https://github.com/jiantaoshen/PriceWatch/blob/35b11722d59eed2690338c7084f67c3e0ecd15fe/backend/Qwen.Eval/Program.cs
[40 English requests]: https://github.com/jiantaoshen/PriceWatch/blob/35b11722d59eed2690338c7084f67c3e0ecd15fe/scripts/qwen-tool-calling.eval.mts
[eval CLI]: https://github.com/jiantaoshen/PriceWatch/blob/35b11722d59eed2690338c7084f67c3e0ecd15fe/scripts/qwen-tool-calling.eval.mts
[Node adapter]: https://github.com/jiantaoshen/PriceWatch/blob/35b11722d59eed2690338c7084f67c3e0ecd15fe/scripts/llamasharp-eval.mts

| Setting | Value for the published runs |
| --- | --- |
| Runtime | LLamaSharp and LLamaSharp.Backend.Cpu 1.1.2 |
| Hardware | AMD Ryzen 5 4600G, six CPU threads, six batch threads, zero GPU layers |
| Context and output | 4,096 context tokens and up to 1,024 output tokens including any reasoning |
| Inference | Flash Attention on, batch size 512, microbatch size 256 |
| Sampling | Temperature 0, top-p 0.9, repeat penalty 1.05, seed 123 |
| Shared prompt | 845 tokens for both models |
| Scoring | One response per case, no forced grammar or retries. With Thinking on, only the final reply after `</think>` is scored. |

The worker processes the shared prefix once and saves its state in memory. It restores that snapshot before each of two warm-up requests and each scored request. The timer includes tokenization, snapshot restoration and generation. It excludes loading, initial prefix preparation and warm-up. P90 is the 36th fastest response out of 40.

## Model files

I quantized both Qwen3.5 models to Q4_K_M myself in Google Colab. For the 4B model, I downloaded the original weights from Qwen’s official Hugging Face repository. These results apply to the specific local files below. Other GGUFs with the same filename or quantization label may behave differently.

| Model in this report | Local file |
| --- | --- |
| Qwen3.5 4B | `Qwen3.5-4B-Q4_K_M.gguf` |
| Qwen3.5 9B | `Qwen3.5-9B-Q4_K_M.gguf` |

<details>
<summary>SHA-256 hashes of the original Qwen3.5 files</summary>

- **4B** `0E8B5FA39043D80F88652A6E71BBB8F213B1C896A2A121E449486033BE4DED9F`
- **9B** `BF149DCEE4F28E16228D3E03CBF92F5D5BA04B2F8BA6941FCB792AE8C8933D43`

</details>

## Design implications

For a conversational prototype, I would start with Qwen3.5 4B. It returned the most exact edit and creation arguments and responded faster than 9B. The current chat uses natural-language requests with separate selection and confirmation steps. The benchmark above measures individual model decisions against simulated tools. See [the chat workflow](ai-chat.md#product-commands).

### Three architecture options

| Approach | How it works | Main trade-off |
| --- | --- | --- |
| C# command rules | The user starts with a keyword such as `newitem:`. C# manages the draft. | Predictable for supported commands. Users have to learn the keywords. |
| Full catalog in the prompt | The user speaks naturally. The model sees all products and proposes a call in one turn. | Simple for small catalogs. Both models guessed IDs with Thinking off when several products matched. |
| Conversational tool calling | The model proposes a search. C# retrieves candidates and controls selection. The model can then draft changes. | Keeps unrelated products out of the prompt. A second inference adds latency, and search quality affects the outcome. |

### From a request to a confirmed change

1. **Interpret the request.** Qwen proposes a lookup, edit, deletion or creation. For an existing product, require a search before accepting any ID. For a new product, collect missing details in the draft.
2. **Resolve the product in C#.** Match individual search terms across product names and stores. If there are no matches, report that and stop. If several products fit, show the candidates and wait for the user to select one. Reject IDs outside the current result set.
3. **Validate the draft.** Accept only a well-formed tool call for the intended action. Reject tool blocks embedded in explanatory text. C# validates fields and prices, rejects conflicting absolute and percentage targets, and calculates percentage changes.
4. **Preview and confirm.** Show the product, store and proposed changes or deletion consequences. Only a standalone `yes` or `ok` for the latest pending preview authorizes a write. A revised draft needs a fresh preview.

For example, “Lower the target for my Adidas shoes by 20%” matches three products. After the user chooses the Stadium Terrex, C# can calculate the change from 550 to 440 SEK and ask for confirmation. Requiring a selection first prevents the model from silently choosing the Amazon pair.
