using AiAvatar.Backend.Errors;
using AiAvatar.Backend.Services.LocalModel;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace AiAvatar.Backend.Tests;

public sealed class ChatGeneratorLifetimeTests
{
    [Fact]
    public void OnlyRecognizedModelFailuresAreTranslated()
    {
        Assert.True(LLamaSharpChatGenerator.IsModelFailure(new FileNotFoundException()));
        Assert.True(LLamaSharpChatGenerator.IsModelFailure(new LLama.Exceptions.RuntimeError("model error")));
        Assert.True(LLamaSharpChatGenerator.IsModelFailure(
            new TypeInitializationException("native", new DllNotFoundException())));
        Assert.False(LLamaSharpChatGenerator.IsModelFailure(new InvalidOperationException()));
        Assert.False(LLamaSharpChatGenerator.IsModelFailure(new NullReferenceException()));
        Assert.False(LLamaSharpChatGenerator.IsModelFailure(new OperationCanceledException()));
        Assert.False(LLamaSharpChatGenerator.IsModelFailure(new LLama.Exceptions.GetLogitsInvalidIndexException(3)));
    }

    [Fact]
    public async Task CancelledInferenceAndRepeatedShutdownDoNotLoadTheModel()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddSingleton<IChatGenerator, LLamaSharpChatGenerator>();
        await using var app = builder.Build();
        var generator = Assert.IsType<LLamaSharpChatGenerator>(app.Services.GetRequiredService<IChatGenerator>());

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            generator.GenerateReplyAsync(null, [], cancellation.Token));

        await generator.DisposeAsync();
        await generator.DisposeAsync();
        var unavailable = await Assert.ThrowsAsync<LocalDependencyUnavailableException>(() =>
            generator.GenerateReplyAsync(null, [], TestContext.Current.CancellationToken));
        Assert.IsType<ObjectDisposedException>(unavailable.InnerException);
    }
}
