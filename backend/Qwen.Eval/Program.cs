using System.Diagnostics;
using System.Text;
using System.Text.Json;
using LLama;
using LLama.Common;
using LLama.Native;
using LLama.Sampling;

// Private worker for scripts/qwen-tool-calling.eval.mts. Only JSON lines go to stdout.
Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stop.Cancel();
};

try
{
    if (args.Length != 1) throw new ArgumentException("Run node scripts/qwen-tool-calling.eval.mts --help.");
    await RunAsync(args[0], stop.Token);
    return 0;
}
catch (OperationCanceledException) when (stop.IsCancellationRequested)
{
    return 130;
}
catch (Exception error)
{
    Console.Error.WriteLine($"LLamaSharp eval failed: {error.Message}");
    return 1;
}

static async Task RunAsync(string path, CancellationToken token)
{
    var parameters = new ModelParams(path)
    {
        ContextSize = 4096, GpuLayerCount = 0, Threads = 6, BatchThreads = 6,
        BatchSize = 512, UBatchSize = 256, FlashAttention = true,
    };
    using var weights = await LLamaWeights.LoadFromFileAsync(parameters, token);
    var architecture = weights.Metadata["general.architecture"];
    var switchable = weights.Metadata.TryGetValue("tokenizer.chat_template", out var template)
        && template.Contains("enable_thinking", StringComparison.Ordinal);
    Console.WriteLine(JsonSerializer.Serialize(new { architecture, switchable }));

    // Prefill once. Restore this same snapshot for every independent request, including warm-ups.
    if (await Console.In.ReadLineAsync(token) is not string line) return;
    var prefix = JsonSerializer.Deserialize<string>(line) ?? throw new InvalidDataException("Missing prefix.");
    using var context = weights.CreateContext(parameters);
    var tokens = context.Tokenize(prefix, addBos: true, special: true);
    var batch = new LLamaBatch();
    int last = await FeedAsync(context, batch, tokens, 0, token);
    using var snapshot = context.GetState();
    using (var warmup = Sampler()) warmup.Sample(context.NativeHandle, last);
    Console.WriteLine(JsonSerializer.Serialize(new { prefixTokens = tokens.Length }));

    while (await Console.In.ReadLineAsync(token) is string request)
    {
        var input = JsonSerializer.Deserialize<Request>(request, JsonSerializerOptions.Web);
        if (input is not { Prompt.Length: > 0, Limit: > 0 and <= 1024 })
            throw new InvalidDataException("Invalid completion request.");
        var timer = Stopwatch.StartNew();
        var prompt = context.Tokenize(input.Prompt, addBos: true, special: true);
        if (prompt.Length <= tokens.Length || !prompt.AsSpan().StartsWith(tokens)
            || prompt.Length + input.Limit > context.ContextSize)
            throw new InvalidDataException("Invalid prompt prefix or context length.");
        context.LoadState(snapshot);
        int index = await FeedAsync(context, batch, prompt, tokens.Length, token);
        using var sampler = Sampler();
        var decoder = new StreamingTokenDecoder(context);
        var output = new StringBuilder();
        double? firstTextMs = null;
        int generated = 0;
        while (generated < input.Limit)
        {
            var next = sampler.Sample(context.NativeHandle, index);
            if (next.IsEndOfGeneration(weights.NativeHandle)) break;
            generated++;
            decoder.Add(next);
            var piece = decoder.Read();
            if (piece.Length > 0) firstTextMs ??= timer.Elapsed.TotalMilliseconds;
            output.Append(piece);
            if (generated == input.Limit) break;
            index = batch.Add(next, prompt.Length + generated - 1, LLamaSeqId.Zero, logits: true);
            await DecodeAsync(context, batch, token);
        }
        timer.Stop();
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            content = output.ToString(), stopType = generated == input.Limit ? "limit" : "eos",
            milliseconds = timer.Elapsed.TotalMilliseconds, firstTextMs, generated,
        }));
    }
}

static DefaultSamplingPipeline Sampler() =>
    new() { Temperature = 0f, TopP = 0.9f, RepeatPenalty = 1.05f, Seed = 123 };

static async Task<int> FeedAsync(LLamaContext context, LLamaBatch batch, LLamaToken[] tokens,
    int start, CancellationToken token)
{
    int index = 0;
    while (start < tokens.Length)
    {
        int count = Math.Min((int)context.BatchSize, tokens.Length - start);
        index = batch.AddRange(tokens.AsSpan(start, count), start, LLamaSeqId.Zero, start + count == tokens.Length);
        await DecodeAsync(context, batch, token);
        start += count;
    }
    return index;
}

static async Task DecodeAsync(LLamaContext context, LLamaBatch batch, CancellationToken token)
{
    var result = await context.DecodeAsync(batch, token);
    if (result != DecodeResult.Ok) throw new InvalidOperationException($"Decode failed ({result}).");
    batch.Clear();
}

internal sealed record Request(string Prompt, int Limit);
