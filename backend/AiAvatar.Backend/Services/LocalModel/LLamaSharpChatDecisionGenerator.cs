using System.Diagnostics;
using System.Text;
using System.Text.Json;
using AiAvatar.Backend.Errors;
using AiAvatar.Backend.Models;
using AiAvatar.Backend.Options;
using LLama;
using LLama.Common;
using LLama.Native;
using LLama.Sampling;
using Microsoft.Extensions.Options;

namespace AiAvatar.Backend.Services.LocalModel;

public sealed class LLamaSharpChatDecisionGenerator(
    IOptions<LLamaSharpOptions> llamaOptions,
    IOptions<ChatModelOptions> chatOptions,
    IOptions<CharacterOptions> characterOptions,
    IHostEnvironment environment,
    ILogger<LLamaSharpChatDecisionGenerator> logger) : IChatDecisionGenerator, IDisposable
{
    private static readonly Grammar DecisionGrammar = new("""
        root ::= "{" ws "\"speech\"" ws ":" ws string ws "," ws "\"language\"" ws ":" ws string ws "," ws "\"emotion\"" ws ":" ws emotion ws "," ws "\"emotionIntensity\"" ws ":" ws intensity ws "," ws "\"gesture\"" ws ":" ws gesture ws "," ws "\"gestureIntensity\"" ws ":" ws intensity ws "}"
        string ::= "\"" char* "\""
        char ::= [^"\\\x00-\x1f] | "\\" (["\\/bfnrt] | "u" [0-9a-fA-F]{4})
        emotion ::= "\"" ("neutral" | "happy" | "sad" | "angry" | "surprised" | "confused") "\""
        gesture ::= "\"" ("none" | "nod" | "shake" | "jump") "\""
        intensity ::= "0" ("." [0-9]{1,6})? | "1" ("." "0"{1,6})?
        ws ::= [ \t\n\r]{0,2}
        """, "root");

    private readonly string _modelPath = Path.GetFullPath(llamaOptions.Value.ModelPath, environment.ContentRootPath);
    private readonly SemaphoreSlim _inferenceGate = new(1, 1);
    private readonly ConversationPromptCache _promptCache = new();
    private LLamaWeights? _weights;
    private LLamaContext? _context;

    public async Task<ModelDecisionResult> CreateDecisionAsync(
        Guid? conversationId, IReadOnlyList<ChatMessage> messages, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(120));
        var clock = Stopwatch.StartNew();

        try
        {
            await _inferenceGate.WaitAsync(timeout.Token);
            try
            {
                var parameters = new ModelParams(_modelPath)
                {
                    ContextSize = (uint)chatOptions.Value.ContextLength,
                    GpuLayerCount = 0,
                };
                double? loadMs = null;
                if (_weights is null)
                {
                    if (!File.Exists(_modelPath))
                    {
                        throw new FileNotFoundException("The configured GGUF model was not found.", _modelPath);
                    }

                    var load = Stopwatch.StartNew();
                    _weights = await LLamaWeights.LoadFromFileAsync(parameters, timeout.Token);
                    loadMs = load.Elapsed.TotalMilliseconds;
                }

                var template = new LLamaTemplate(_weights) { AddAssistant = true };
                template.Add("system", AvatarSystemPrompt.Build(characterOptions.Value));
                foreach (var message in messages)
                {
                    template.Add(message.Role, message.Content.Replace("<|", "<\u200B|", StringComparison.Ordinal));
                }

                var prompt = Encoding.UTF8.GetString(template.Apply());
                var context = _context ??= _weights.CreateContext(parameters);
                var promptTokens = context.Tokenize(prompt, addBos: true, special: true);
                if (promptTokens.Length == 0 || promptTokens.Length + chatOptions.Value.MaxOutputTokens > context.ContextSize)
                {
                    throw new InvalidOperationException("The rendered chat prompt does not fit the configured context window.");
                }

                var reusedTokens = _promptCache.BeginPrompt(conversationId, promptTokens);
                var sequence = LLamaSeqId.Zero;
                if (reusedTokens == 0 || !TryRetainPrefix(context, sequence, reusedTokens))
                {
                    context.NativeHandle.MemoryClear(data: true);
                    reusedTokens = 0;
                }

                var batch = new LLamaBatch();
                var logitsIndex = 0;
                var prefill = Stopwatch.StartNew();
                for (var start = reusedTokens; start < promptTokens.Length;)
                {
                    var count = Math.Min((int)context.BatchSize, promptTokens.Length - start);
                    var isLastBatch = start + count == promptTokens.Length;
                    logitsIndex = batch.AddRange(promptTokens.AsSpan(start, count), start, sequence, isLastBatch);
                    await DecodeAsync(context, batch, timeout.Token);
                    start += count;
                }
                prefill.Stop();

                using var sampler = new DefaultSamplingPipeline
                {
                    Temperature = (float)chatOptions.Value.Temperature,
                    TopP = 0.9f,
                    RepeatPenalty = 1.05f,
                    Grammar = DecisionGrammar,
                };
                var output = new StringBuilder();
                var decoder = new StreamingTokenDecoder(context);
                var generatedTokens = 0;
                var complete = false;
                double? firstTokenMs = null;
                double? lastTokenMs = null;
                var maxOutputTokens = chatOptions.Value.MaxOutputTokens;
                while (generatedTokens < maxOutputTokens)
                {
                    timeout.Token.ThrowIfCancellationRequested();
                    var token = sampler.Sample(context.NativeHandle, logitsIndex);
                    if (token.IsEndOfGeneration(_weights.NativeHandle))
                    {
                        break;
                    }

                    generatedTokens++;
                    decoder.Add(token);
                    var piece = decoder.Read();
                    if (piece.Length > 0)
                    {
                        lastTokenMs = clock.Elapsed.TotalMilliseconds;
                        firstTokenMs ??= lastTokenMs;
                        output.Append(piece);
                        if (piece.Contains('}') && IsCompleteObject(output))
                        {
                            complete = true;
                            break;
                        }
                    }

                    if (generatedTokens < maxOutputTokens)
                    {
                        logitsIndex = batch.Add(token, promptTokens.Length + generatedTokens - 1, sequence, logits: true);
                        await DecodeAsync(context, batch, timeout.Token);
                    }
                }

                timeout.Token.ThrowIfCancellationRequested();
                var tokensPerSecond = lastTokenMs - firstTokenMs is double decodeMs && decodeMs > 0
                    ? (generatedTokens - 1) * 1000d / decodeMs
                    : (double?)null;
                var modelName = Path.GetFileNameWithoutExtension(_modelPath);
                logger.LogInformation(
                    "LLamaSharp {Model} loadMs={LoadMs:F1} promptTokens={PromptTokens} reusedPromptTokens={ReusedPromptTokens} prefillMs={PrefillMs:F1} firstTokenMs={FirstTokenMs:F1} tokensPerSecond={TokensPerSecond:F2}",
                    modelName, loadMs, promptTokens.Length, reusedTokens, prefill.Elapsed.TotalMilliseconds,
                    firstTokenMs, tokensPerSecond);
                var result = AvatarDecisionOutput.Parse(output.ToString(),
                    new ModelTelemetry(modelName, clock.Elapsed.TotalMilliseconds, loadMs, promptTokens.Length, generatedTokens));

                // Keep only prompt positions. Generated JSON becomes history via the database.
                return complete && TryRetainPrefix(context, sequence, promptTokens.Length)
                    ? result with { PromptCacheTicket = _promptCache.Stage(promptTokens) }
                    : result;
            }
            catch
            {
                _promptCache.Clear();
                _context?.Dispose();
                _context = null;
                throw;
            }
            finally
            {
                _inferenceGate.Release();
            }
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new LocalDependencyTimeoutException(
                "LLamaSharp", "The local model took too long to respond.",
                "LLamaSharp exceeded the 120 second inference timeout.", exception);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new LocalDependencyUnavailableException(
                "LLamaSharp", "The local model could not generate a reply. Check the GGUF file and backend logs.",
                $"LLamaSharp failed for '{_modelPath}': {exception.Message}", exception);
        }
    }

    public void ConfirmConversation(Guid promptCacheTicket, Guid conversationId) =>
        _promptCache.Confirm(promptCacheTicket, conversationId);

    public void InvalidateConversation(Guid conversationId) =>
        _promptCache.Invalidate(conversationId);

    private static bool TryRetainPrefix(LLamaContext context, LLamaSeqId sequence, int length)
    {
        var native = context.NativeHandle;
        try
        {
            native.MemorySequenceRemove(sequence, length, -1);
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        return (int)native.MemorySequenceMinPosition(sequence) == 0 &&
            (int)native.MemorySequenceMaxPosition(sequence) == length - 1;
    }

    private static async Task DecodeAsync(LLamaContext context, LLamaBatch batch, CancellationToken cancellationToken)
    {
        var result = await context.DecodeAsync(batch, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (result != DecodeResult.Ok)
        {
            throw new InvalidOperationException($"LLamaSharp decode failed with {result}.");
        }

        batch.Clear();
    }

    public (string? ModelName, string Message) GetModelStatus()
    {
        return File.Exists(_modelPath)
            ? (Path.GetFileNameWithoutExtension(_modelPath), "The LLamaSharp GGUF model file is installed.")
            : (null, $"The configured GGUF file is missing: {Path.GetFileName(_modelPath)}.");
    }

    private static bool IsCompleteObject(StringBuilder output)
    {
        try
        {
            using var json = JsonDocument.Parse(output.ToString());
            return json.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            // A closing brace inside a speech string does not complete the object.
            return false;
        }
    }

    public void Dispose()
    {
        _inferenceGate.Wait();
        try
        {
            _context?.Dispose();
            _weights?.Dispose();
        }
        finally
        {
            _inferenceGate.Dispose();
        }
    }
}
