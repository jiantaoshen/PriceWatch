using AiAvatar.Backend.Models;
using AiAvatar.Backend.Services.LocalModel;
using AiAvatar.Backend.Services.Products;

namespace AiAvatar.Backend.Tests;

internal sealed class ProductRequestStub(Func<string, ProductRequestIntent?> classify)
    : IChatGenerator, IProductRequestExtractor
{
    public int Calls { get; private set; }

    public Task<ProductRequestIntent?> ExtractRequestAsync(string text, CancellationToken token)
    {
        Calls++;
        return Task.FromResult(classify(text));
    }

    public Task<ChatReply> GenerateReplyAsync(Guid? conversationId, IReadOnlyList<ChatMessage> messages,
        CancellationToken cancellationToken) => Task.FromResult(PersistenceTestFixture.Result("Ordinary chat"));

    public void ConfirmConversation(Guid promptCacheTicket, Guid conversationId) { }
    public void InvalidateConversation(Guid conversationId) { }
    public (string? ModelName, string Message) GetModelStatus() => ("test", "ready");
}
