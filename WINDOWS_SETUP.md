# Windows 11 setup

## Required software

Install:

- Windows 11 x64
- .NET 11 SDK x64
- Node.js 22.22 or newer, including npm
- Git

Verify from PowerShell:

```powershell
dotnet --version
node --version
npm --version
git --version
```

The application uses Qwen3 4B Instruct 2507 in the Q4_K_M GGUF format.

## First-time setup

Run commands from the repository root.

### 1. Install the GGUF model

Follow the [manual model download instructions](CHAT%20README.md#download-the-model). To use a GGUF you already have elsewhere, set `LLamaSharp__ModelPath` in the terminal that will start the chat backend.

### 2. Install the frontend dependencies

```powershell
npm ci
```

The launcher restores the backend NuGet packages on the first run. Set `LLamaSharp__ModelPath` in the root `.env.local` to use a GGUF file outside the default model folder. `VITE_API_BASE_URL` can override the default chat proxy.

## Start

Start Vite, the PriceWatch backend, and the AI backend from the repository root.

```powershell
npm run dev
```

LLamaSharp loads the model on the first chat request. The health endpoint reports the configured model file when it is present. [Frontend](http://127.0.0.1:3000) · [Chat API health](http://127.0.0.1:3000/ai/health)

`npm run build` writes the browser app to `dist/`. With the dev server stopped, run `npm run start` to preview that build with both APIs on port 3000.

## Verify

Run the chat backend tests, frontend tests, type check, and production build from the repository root.

```powershell
dotnet run --project backend/AiAvatar.Backend.Tests -c Release
npm run test:chat
npm run typecheck
npm run build
```

## Database

The chat API creates its own SQLite database at startup.

```text
data/ai-avatar.sqlite3
```

PriceWatch uses `data/pricewatch.sqlite3`. To apply the chat migrations manually, run the following command from the repository root.

```powershell
dotnet ef database update --project backend/AiAvatar.Backend
```

The database file itself is local runtime state and should not be committed.

## Troubleshooting

### The chat model is unavailable

Check the GGUF path in `LLamaSharp:ModelPath` and the backend logs. To use a model in another folder, set `LLamaSharp__ModelPath` before starting the backend.

### Historical raw inference benchmark

The migration benchmark ran one cold and three warm requests per engine. The model was unloaded before the cold request. Windows could still cache the file. The benchmark used raw prompts to measure generation.

The local comparison used LLamaSharp 0.30.0 and Ollama 0.40.22 on the Ryzen 5 4600G and GTX 1650 system. Both providers used CPU inference, a 4,096-token context, greedy sampling, and a 64-token output limit. The benchmark verified the GGUF SHA-256 `85e4a5b7b8ef0e48af0e8658f5aaab9c2324c76c1641493f4d1e25fce54b18b9`.

| Metric | LLamaSharp | Ollama |
| --- | ---: | ---: |
| Cold model load | 2.38 s | 3.47 s |
| Cold first text | 3.10 s | 3.95 s |
| Median warm first text | 708 ms | 477 ms |
| Median warm decode throughput | 11.59 tokens/s | 15.33 tokens/s |
| Maximum sampled total GPU memory | 1,197 MiB | 1,157 MiB |

Total GPU memory includes desktop activity and other processes. Both runs set GPU offload to zero.

The full chat endpoint was also checked with an English reply followed by a Chinese reply in the same conversation. LLamaSharp returned both in 17.5 s and 14.5 s. Ollama reported 15.5 s and 4.3 s of inference. These two smoke-test turns include the avatar prompt and structured JSON output. Their output lengths differed, and the numbers are individual observations.

### Four-turn dialogue and playback benchmark

The comparison used the same Qwen GGUF on CPU with temperature 0, the avatar prompt and structured response, the normal SQLite chat path, and Kokoro. Each provider ran the same four user messages twice, in LLamaSharp–Ollama–Ollama–LLamaSharp order. Each run started with an unloaded chat model and fresh speech sessions. The four messages asked for encouragement after finishing a software project, one maintenance tip, the tip in Mandarin, and an example in Mandarin.

First token means the first nonempty model output. Full reply ends when the browser has received and parsed the chat response. Playback starts when the project's audio controller reports a successful browser `Audio.play()` in the WebView2 test page. The first Mandarin reply includes first-use loading of Kokoro's Mandarin model.

| Phase | Metric | LLamaSharp | Ollama |
| --- | --- | ---: | ---: |
| Cold, turn 1 | First token | 14.10 s | 12.53 s |
| Cold, turn 1 | Full reply | 17.43 s | 16.98 s |
| Cold, turn 1 | Playback starts | 20.89 s | 20.74 s |
| Warm, turns 2–4 | First token | 0.84 s | 1.07 s |
| Warm, turns 2–4 | Full reply | 5.27 s | 5.89 s |
| Warm, turns 2–4 | Playback starts | 8.05 s | 8.77 s |

These are medians of two cold and six warm turns per provider. The warm replies contained a median of 54 generated tokens with LLamaSharp and 58 with Ollama. Their audio lasted a median of 4.19 s and 4.91 s respectively, so playback latency reflects both the generated reply and the engine. The warm median from receiving the WAV to browser playback was about 14 ms for both providers.

### Frontend dependency state is inconsistent

Reinstall from the root lockfile.

```powershell
npm ci
```

This removes the existing install and recreates it from `package-lock.json`.

