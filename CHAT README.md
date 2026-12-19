# Local AI chat

PriceWatch runs the text chat backend separately from its product tracker. Start with the [Windows setup guide](WINDOWS_SETUP.md).

***************
## Dicisions
### Migrating from Next.js to React + Vite
Since this project won’t be published online, I’m going to migrate it from Next.js to React with Vite to simplify the architecture. We don’t need server-side rendering (SSR) or Next.js’s SEO features.

**************
### Historical TTS benchmark
Hardware: GTX 1650 4GB + Ryzen 5 4600G + 32GB RAM

| TTS | Real time factor (include cold and hot load, medeltime of 10 conversations) |
| --- | --- |
| Kokoro TTS | 0.287 |
| Cosyvocie 3 | 2.507 |

This project prioritizes low latency for the character’s spoken replies. On our current hardware and configuration, Kokoro achieved a median real-time factor (RTF) of 0.287, compared with 2.507 for CosyVoice3. We’re comfortable using preset voices and retaining some emotional expression through subtle adjustments to speaking rate.

CosyVoice3’s ability to clone a voice from a reference recording, follow explicit emotion instructions, and synthesize speech in languages beyond Chinese and English falls outside the project’s current core requirements. We switched to Kokoro and removed CosyVoice3’s Python inference service and its dependencies to simplify deployment and reduce maintenance.

***************
### Migrating from Ollama to LLamaSharp

#### Why this change?

Using LLamaSharp as a NuGet package instead of requiring a separate Ollama installation simplifies dependency management and makes the C# project easier to maintain.

#### What changed

AIChat still uses the same Qwen3 4B Q4_K_M GGUF model. Inference now runs inside the .NET backend through LLamaSharp.

#### What went wrong

The initial LLamaSharp implementation kept the model weights in memory but created a fresh inference context for every turn. It recomputed the system prompt and conversation history each time. Ollama reused the KV cache for the shared prompt prefix, which gave it a noticeably lower time to first token in follow-up turns.

#### How fixed

LLamaSharp now reuses the exact token prefix from the last committed prompt in the same conversation. When older history falls out of the context window, only the matching prefix is retained. Switching conversations or canceling inference invalidates the cache.

With the model already loaded, reusing **583 of 611 prompt tokens** reduced time to first token from **11.49 s to 0.77 s**.

#### Benchmark results

Both providers ran the same four-turn conversation twice on CPU. The values below are medians. Playback was measured when the browser started playing the Kokoro audio.

| Scenario | Metric | LLamaSharp | Ollama |
| --- | --- | ---: | ---: |
| Cold start | Full reply received | 17.43 s | **16.98 s** |
| Cold start | Playback started | 20.89 s | **20.74 s** |
| Follow-up turns | Full reply received | **5.27 s** | 5.89 s |
| Follow-up turns | Playback started | **8.05 s** | 8.77 s |

#### Outcome

Both providers delivered similar end-to-end responsiveness on the current hardware and playback flow. The main benefit of the migration is simpler deployment because normal startup no longer requires a separate Ollama service. Context reuse resolved the biggest latency regression in the initial LLamaSharp integration.
*****************

## Quick Start

### Download the model

Download the GGUF file and save it at the path below, relative to the repository root. Create the model directory if needed.

| Model | Download | Save as |
| --- | --- | --- |
| Qwen3 4B Instruct 2507 Q4_K_M | [Hugging Face GGUF](https://huggingface.co/fzhnk/qwen3-4b-instruct-2507-gguf/blob/main/qwen3-4b-instruct-2507-q4_K_M.gguf) | `tools/llm/models/qwen3-4b-instruct-2507-q4_k_m.gguf` |

### Start the app

For the first run, install the prerequisites and frontend dependencies in the [Windows 11 setup guide](WINDOWS_SETUP.md). Then start the backend and frontend in separate terminals from the repository root.

```powershell
npm run dev:ai
```

```powershell
npm run dev
```

Open the [local app](http://localhost:3000).

## How It Works

```text
You type a message
        ↓
LLamaSharp generates a text reply
        ↓
The conversation and model name are saved in data/ai-avatar.sqlite3
        ↓
The reply appears in the conversation log
```

The model generates replies. The application manages history, validation, and retries.

> **LLM for semantic decisions. Deterministic code for control.**

## Built With

| Area | Technology |
| --- | --- |
| AI model | Qwen GGUF + LLamaSharp |
| Frontend | React + Vite + TypeScript |
| Backend | ASP.NET Core + C# |
| Memory | SQLite + EF Core |
| Platform | Windows 11 |

## Verify Your Setup

Run the [backend tests and frontend checks](WINDOWS_SETUP.md#verify).

## Documentation

- **[Windows Setup](WINDOWS_SETUP.md)** - installation, prerequisites, startup, and recovery
- **[Historical voice benchmarks](VOICE_TTS_SETUP_WINDOWS.md)** - results from the earlier Kokoro implementation
- **[Project Notes](PROJECT_NOTES.md)** - architecture, engineering decisions, and implementation details
