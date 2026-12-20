# Historical benchmarks

[Home](../README.md) · [Engineering decisions](decisions.md) · [Current chat implementation](ai-chat.md)

These measurements come from earlier development runs. The current application returns text only. Ollama, Kokoro, CosyVoice3, and the WebView2 playback harness appear here to document those experiments. None is a setup dependency.

The recorded test machine had an **AMD Ryzen 5 4600G**, an **NVIDIA GTX 1650 with 4 GB of VRAM**, and **32 GB of RAM**. The language model was Qwen3 4B Instruct 2507, quantized as Q4_K_M GGUF.

## Prompt reuse

With the model already loaded, the initial LLamaSharp implementation created a fresh inference context on each turn. Reusing the matching prefix of a committed prompt reduced the work needed before generating the next reply.

| Measurement | Recorded value |
| --- | ---: |
| Shared prefix | 583 of 611 prompt tokens |
| Time to first token before reuse | 11.49 s |
| Time to first token with reuse | 0.77 s |

This observation compares two LLamaSharp implementations on a particular prompt. The provider comparisons below used different workloads and timing boundaries.

## Raw inference

LLamaSharp 0.30.0 and Ollama 0.40.22 each ran one cold request and three warm requests using raw prompts. Both used CPU inference, zero GPU offload, a 4,096-token context, greedy sampling, and a 64-token output limit. The model was unloaded before the cold request. Windows could still have cached the file.

The benchmark recorded this SHA-256 for the GGUF file.

```text
85e4a5b7b8ef0e48af0e8658f5aaab9c2324c76c1641493f4d1e25fce54b18b9
```

| Metric | LLamaSharp | Ollama |
| --- | ---: | ---: |
| Cold model load | 2.38 s | 3.47 s |
| Cold first text | 3.10 s | 3.95 s |
| Median warm first text | 708 ms | 477 ms |
| Median warm decode throughput | 11.59 tokens/s | 15.33 tokens/s |
| Maximum sampled total GPU memory | 1,197 MiB | 1,157 MiB |

The GPU reading includes desktop activity and other processes. LLamaSharp loaded the model sooner in this run. Ollama returned warm text sooner and decoded more tokens per second.

### Two-turn endpoint check

A separate smoke test used the full avatar prompt and structured JSON response. The second message continued the same conversation in Chinese.

| Turn | LLamaSharp reply time | Ollama reported inference time |
| --- | ---: | ---: |
| English reply | 17.5 s | 15.5 s |
| Chinese reply | 14.5 s | 4.3 s |

These are individual observations. The replies had different lengths and the two timers measured different parts of the request. They cannot establish a provider speed ranking.

## Four-turn dialogue and playback

The historical end-to-end test used the same Qwen GGUF on CPU with temperature 0, the avatar prompt, structured output, the normal SQLite chat path, and Kokoro speech synthesis. Each provider ran the same four-turn conversation twice, in LLamaSharp–Ollama–Ollama–LLamaSharp order. Each run began with an unloaded chat model and fresh speech sessions.

The user asked for encouragement after finishing a software project, one maintenance tip, the tip in Mandarin, and an example in Mandarin. The first Mandarin reply included the initial load of Kokoro's Mandarin model.

| Timing point | Measurement ended when |
| --- | --- |
| First token | The model produced its first nonempty output. |
| Full reply | The browser received and parsed the chat response. |
| Playback starts | The audio controller reported a successful `Audio.play()` call in the WebView2 test page. |

Each cold value is the median of two first turns per provider. Each warm value is the median of six subsequent turns per provider.

| Phase | Metric | LLamaSharp | Ollama |
| --- | --- | ---: | ---: |
| Cold, turn 1 | First token | 14.10 s | 12.53 s |
| Cold, turn 1 | Full reply | 17.43 s | 16.98 s |
| Cold, turn 1 | Playback starts | 20.89 s | 20.74 s |
| Warm, turns 2–4 | First token | 0.84 s | 1.07 s |
| Warm, turns 2–4 | Full reply | 5.27 s | 5.89 s |
| Warm, turns 2–4 | Playback starts | 8.05 s | 8.77 s |

| Warm-turn median | LLamaSharp | Ollama |
| --- | ---: | ---: |
| Generated tokens | 54 | 58 |
| Audio duration | 4.19 s | 4.91 s |
| WAV received to browser playback | About 14 ms | About 14 ms |

Reply length and speech duration influence the playback result. Both providers delivered similar end-to-end responsiveness on this machine. Simpler deployment was the main reason for choosing LLamaSharp.

## Speech synthesis

The earlier voice interface compared speech engines across 10 conversations, including cold and warm runs. Real-time factor (RTF) is the time spent synthesizing audio divided by the duration of the resulting audio. Lower values mean faster synthesis.

| Engine | Median RTF |
| --- | ---: |
| Kokoro TTS | 0.287 |
| CosyVoice3 | 2.507 |

Kokoro could generate audio faster than it played on the test machine. That result informed the [historical speech decision](decisions.md#speech-synthesis). The current text chat has no playback stage.
