using AiAvatar.Backend.Data;
using AiAvatar.Backend.Models;
using Microsoft.EntityFrameworkCore;

namespace AiAvatar.Backend.Services.Products;

public sealed class ProductCreationService(
    AvatarDbContext db, PriceWatchClient priceWatch, LocalModel.IChatGenerator? generator = null)
{
    internal async Task<ChatReply?> TryHandleAsync(ChatRequest request, CancellationToken token)
    {
        var command = ProductParser.Command.Match(request.Message);
        var previous = request.ConversationId is Guid id
            ? ProductAction.Read(await db.Messages.AsNoTracking()
                .Where(m => m.ConversationId == id && m.Role == "assistant")
                .OrderByDescending(m => m.CreatedAtUtc).ThenByDescending(m => m.Id)
                .Select(m => m.ProductActionJson).FirstOrDefaultAsync(token))
            : null;
        var pending = previous?.Status is "incomplete" or "preview" or "retry" or "invalid" ? previous.Draft : null;
        if (!command.Success && pending is null) return null;

        var answer = request.Message.Trim().TrimEnd('.', '!', ',').Trim().ToLowerInvariant();
        if (answer is "no" or "n" or "cancel" or "stop" or "never mind" or "don't create")
            return Reply("cancelled", previous?.Status == "retry"
                ? "Retries stopped. The last save is unconfirmed. Please check Products first."
                : "Cancelled. No product was created.");

        var confirm = answer is "yes" or "y" or "ok" or "okay" or "sure" or "confirm" or "create"
            or "create it" or "go ahead" or "do it";
        // Browser replies identify the exact preview on screen. Another tab may have edited it.
        var stale = confirm && pending is not null && request.VisibleProductId is { } visible
            && visible != pending.Id.ToString();
        if (confirm && !stale && pending is not null && previous?.Status is "preview" or "retry")
        {
            // Once submitted, finish recording the outcome even if the browser disconnects.
            token.ThrowIfCancellationRequested();
            var result = await priceWatch.CreateAsync(pending, CancellationToken.None);
            const string unavailable = "I can't access PriceWatch. Start both local services with npm run dev, then reply ok.";
            var reply = result switch
            {
                ProductCreated => Reply("created", $"Created {pending.Name}.", pending),
                // A failed retry cannot disprove a previous write whose response was lost.
                _ when previous.Status == "retry" => Unconfirmed(pending),
                ProductRejected => Rejected(pending),
                ProductUnavailable => Reply("preview", unavailable, pending, unavailable),
                ProductOutcomeUnknown => Unconfirmed(pending),
            };
            return reply with { ProductSubmissionAttempted = true };
        }
        if (previous?.Status == "retry")
            return Reply("retry",
                "The last save is unconfirmed. Reply ok to retry the same product or cancel to stop and check Products.", pending);

        var notice = stale ? "The draft changed. Review the latest preview and confirm again."
            : command.Success && pending is not null ? "The new draft replaces the previous one." : null;
        string WithNotice(string message) => notice is null ? message : notice + "\n" + message;
        var draft = confirm ? pending : await ProductParser.ParseAsync(
            request.Message[command.Length..], command.Success ? null : pending, generator as IProductIntentExtractor, token);
        if (draft is null)
            return Reply("invalid", WithNotice(
                "Please provide a product URL, name and target price.\nFor example, newitem: https://example.se Notebook target price is 20"));

        if (previous?.Status == "invalid" && pending is not null && pending == draft)
            return Rejected(pending);
        if (previous?.Status is "preview" or "invalid" && pending != draft && !command.Success)
            draft = draft with { Id = Guid.NewGuid() };

        var question = draft switch
        {
            { Url: null } => "Please provide a valid product URL (http or https).",
            { Name: null } => "What is the product name?",
            { TargetPrice: null } => "What is the target price? Enter a positive amount, such as 20 kr.",
            _ => null,
        };
        if (question is not null) return Reply("incomplete", WithNotice(question), draft);

        if (!confirm && !command.Success && draft == pending)
            notice = "The preview is unchanged. The target price must be positive. Try price -20% or set it directly with price 40 kr.";

        var currency = draft.Currency == "SEK" ? "kr" : draft.Currency;
        var preview = FormattableString.Invariant($"""
            Create:
            Name: {draft.Name}
            URL: {draft.Url}
            Store: {draft.Store}
            Target price: {draft.TargetPrice:0.####} {currency}
            Reply yes or ok to create this product. Reply cancel to discard it.
            """);
        return Reply("preview", WithNotice(preview), draft, notice);
    }

    private static ChatReply Rejected(ProductDraft draft) =>
        Reply("invalid", "PriceWatch rejected the product details. Edit the URL, name or price and confirm again, or reply cancel.", draft);

    private static ChatReply Unconfirmed(ProductDraft draft) =>
        Reply("retry", "I couldn't confirm whether PriceWatch saved the product. Check Products first, then reply ok to retry or cancel to stop.", draft);

    private static ChatReply Reply(string status, string text, ProductDraft? draft = null, string? notice = null) =>
        new(text, null, new ProductAction(status, draft, notice));
}
