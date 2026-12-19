<!-- General Windows installation belongs in WINDOWS_SETUP.md. -->
# Historical avatar speech setup and benchmarks

This document records the former Kokoro implementation. For current text chat setup, see [Windows setup](WINDOWS_SETUP.md).

Follow [WINDOWS_SETUP.md](WINDOWS_SETUP.md) for Windows prerequisites and installation.

Kokoro runs in the ASP.NET Core process via the `KokoroSharp.CPU` NuGet package. The default voices are `zf_001` for Mandarin (v1.1-zh) and `af_heart` for English (v1.0). Both use upstream FP32 ONNX models. The backend maps avatar emotion to a bounded speaking speed and returns WAV to the browser.

## Models and voices

Follow the [manual model download instructions](README.md#download-the-models). Each language uses its own ONNX file. You can download only the model for the language you plan to use.

Configure the model paths and preset voices under `Kokoro` in `backend/appsettings.json`. Kokoro loads each model on its first use and logs the load time. Check `kokoroModelsInstalled` at [the backend health endpoint](http://localhost:5191/health) to confirm the model files are present.

## Runtime behavior

```text
Qwen response
    ↓
speech + language + emotion + intensity
    ↓
C# validation + TtsSpeechPolicy
    ↓
backend speechCapability
    ├─ supported   → frontend may request /api/speech
    │                  ↓
    │              backend re-checks persisted language
    │                  ↓
    │              Kokoro → WAV → Browser Audio
    └─ unsupported → text only
```

The LLM does not control unrestricted audio parameters. C# maps semantic output into bounded TTS behavior.

The Chat API returns `speechCapability.supported` from the backend's `TtsSpeechPolicy`. The frontend uses this flag to decide whether to request audio.

Replies in other languages remain available as text. For direct calls to `/api/speech`, the backend reloads the persisted assistant message and validates its language before synthesis.

If speech synthesis fails, the assistant text remains available. Check `kokoroModelsInstalled` and the backend logs for the affected language. If necessary, verify the model filename and its configured path before replaying the reply.

## Measure RTF

RTF is synthesis wall-clock time divided by the duration of the generated WAV. At 1.0, audio takes as long to generate as it does to play. A lower value is faster. Kokoro's measurement includes WAV encoding and starts after model loading and after acquiring the inference slot.

Replay the same reply in the browser or call `POST /api/speech` with `{"messageId":"<assistant-message-id>"}`. Use one warm-up call and take the median RTF from at least three subsequent sequential calls in the backend logs. SQLite keeps the latest successful measurement for each message and retains historical measurements by provider.

```sql
SELECT MessageId, Provider, Model, VoiceSource, SynthesisDurationMs, AudioDurationMs, RealTimeFactor
FROM TtsTelemetry
WHERE RealTimeFactor IS NOT NULL
ORDER BY MessageId, Provider;
```

### Historical Kokoro and CosyVoice3 comparison

These 2026-12-12 runs used the same two prompts and neutral speech at speed 1.0. Each engine had one warm-up and three timed calls per language. The timings include WAV encoding and exclude model loading and local HTTP. Kokoro ran on CPU in C# with the configured FP32 ONNX models. CosyVoice3 used the existing low-VRAM mixed-precision profile on the GTX 1650 (4 GB) and the bundled demo voice.

| Sample | Kokoro CPU median RTF (range) | CosyVoice3 median RTF (range) |
| --- | ---: | ---: |
| Mandarin | 0.287 (0.286–0.288) | 2.594 (2.507–3.550) |
| English | 0.285 (0.282–0.296) | 2.263 (2.151–2.311) |

- Mandarin sample: 你好，我们正在测试本地语音合成的速度。
- English sample: Hello, we are measuring how quickly the local speech engine can generate audio.
