using AiAvatar.Backend.Data;
using AiAvatar.Backend.Models;
using Microsoft.EntityFrameworkCore;

namespace AiAvatar.Backend.Services.Products;

public sealed partial class ProductCommandService(
    AvatarDbContext db, PriceWatchClient priceWatch, LocalModel.IChatGenerator? generator = null)
{
    private IProductIntentExtractor? DraftExtractor(ChatRequest request) =>
        request.Mode == "fixed" ? null : generator as IProductIntentExtractor;

    internal async Task<ChatReply?> TryHandleAsync(ChatRequest request, CancellationToken token)
    {
        var previous = request.ConversationId is Guid id
            ? ProductAction.Read(await db.Messages.AsNoTracking()
                .Where(m => m.ConversationId == id && m.Role == "assistant")
                .OrderByDescending(m => m.CreatedAtUtc).ThenByDescending(m => m.Id)
                .Select(m => m.ProductActionJson).FirstOrDefaultAsync(token))
            : null;
        var pending = previous is { Operation: "create", Status: "incomplete" or "preview" or "retry" or "invalid" }
            ? previous.Draft : null;
        var existing = previous is { Operation: "change" or "delete", Status: "selecting" or "editing" or "preview" };

        if (previous?.Status != "retry" && await TryStartFixedCommandAsync(request.Message, token) is { } command)
            return command;

        var answer = request.Message.Trim().ToLowerInvariant();
        if (previous is { Operation: "search", Selection: { HasNext: true } results } && answer == "next")
            return await SearchAsync("search", results.Query, results.Page + 1, token, archivedOnly: results.ArchivedOnly);

        var confirm = answer is "yes" or "ok";
        var shortAnswer = answer.TrimEnd('.', '!', '?', ',').TrimEnd();
        var acknowledgement = shortAnswer is "yes" or "y" or "ok" or "okay" or "sure" or "confirm"
            or "create" or "create it" or "go ahead" or "do it";
        var cancel = shortAnswer is "no" or "n" or "cancel" or "stop" or "never mind"
            or "don't create" or "don't delete" or "don't change";

        if (pending is null && !existing)
        {
            if (request.Mode == "fixed")
                return Reply("invalid", "Start with @create, @read, @update or @delete.", operation: "none");
            return acknowledgement || cancel ? null : await TryStartProductRequestAsync(request.Message, token);
        }

        if (cancel)
        {
            if (existing) return Reply("cancelled", "Cancelled. Nothing was changed.", operation: previous!.Operation);
            return Reply("cancelled", previous?.Status == "retry"
                ? "Retries stopped. The last save is unconfirmed. Please check Products first."
                : "Cancelled. No product was created.");
        }

        if (existing) return await HandleExistingAsync(request, previous!, confirm, token);
        return await ContinueCreationAsync(request, previous!, pending!, confirm, acknowledgement, token);
    }

    private async Task<ChatReply?> TryStartFixedCommandAsync(string message, CancellationToken token)
    {
        var parts = message.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var arguments = parts.Length == 2 ? parts[1] : "";
        switch (parts.FirstOrDefault()?.ToLowerInvariant())
        {
            case "@create":
                var empty = new ProductDraft(Guid.NewGuid());
                var draft = await ProductParser.ParseAsync(arguments, empty, null, token);
                return ReviewCreation(draft ?? empty);
            case "@read":
                return await SearchAsync("search", arguments, 1, token);
            case "@update":
                return await SearchAsync("change", arguments, 1, token);
            case "@delete":
                return await SearchAsync("delete", arguments, 1, token);
            default:
                return null;
        }
    }

    private async Task<ChatReply> ContinueCreationAsync(ChatRequest request, ProductAction previous,
        ProductDraft pending, bool confirm, bool acknowledgement, CancellationToken token)
    {
        // Browser replies identify the exact preview on screen. Another tab may have edited it.
        var stale = confirm && request.VisibleProductId is { } visible && visible != pending.Id.ToString();
        if (confirm && !stale && previous.Status is "preview" or "retry")
        {
            // Once submitted, finish recording the outcome even if the browser disconnects.
            token.ThrowIfCancellationRequested();
            var result = await priceWatch.CreateAsync(pending, CancellationToken.None);
            const string unavailable = "I can't access PriceWatch. Start both local services with npm run dev, then reply ok.";
            var reply = result switch
            {
                ProductSaved => Reply("created", $"Created {pending.Name}.", pending),
                // A failed retry cannot disprove a previous write whose response was lost.
                _ when previous.Status == "retry" => Unconfirmed(pending),
                ProductRejected => Rejected(pending),
                ProductUnavailable => Reply("preview", unavailable, pending, unavailable),
                ProductOutcomeUnknown => Unconfirmed(pending),
            };
            return reply with { ProductSubmissionAttempted = true };
        }
        if (previous.Status == "retry")
            return Reply("retry",
                "The last save is unconfirmed. Reply ok to retry the same product or cancel to stop and check Products.", pending);

        var draft = acknowledgement ? pending : (await ProductParser.ParseAsync(
            request.Message, pending, DraftExtractor(request), token)) ?? pending;
        if (previous.Status == "invalid" && pending == draft)
            return Rejected(pending);
        if (previous.Status is "preview" or "invalid" && pending != draft)
            draft = draft with { Id = Guid.NewGuid() };

        var notice = stale ? "The draft changed. Review the latest preview and confirm again."
            : acknowledgement && !confirm ? "Reply with only yes or ok to confirm a complete preview."
            : !confirm && draft == pending ? "The draft is unchanged. Send a new name, link or target price, or reply cancel."
            : null;
        return ReviewCreation(draft, notice);
    }

    private static ChatReply ReviewCreation(ProductDraft draft, string? notice = null)
    {
        var question = draft switch
        {
            { Url: null } => "Please provide a valid product URL (http or https).",
            { Name: null } => "What is the product name?",
            { TargetPrice: null } => "What is the target price? Enter a positive amount, such as 20 kr.",
            _ => null,
        };
        if (question is not null) return Reply("incomplete", WithNotice(question), draft, notice);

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

        string WithNotice(string message) => notice is null ? message : notice + "\n" + message;
    }

    private static ChatReply Rejected(ProductDraft draft) =>
        Reply("invalid", "PriceWatch rejected the product details. Edit the URL, name or price and confirm again, or reply cancel.", draft);

    private static ChatReply Unconfirmed(ProductDraft draft) =>
        Reply("retry", "I couldn't confirm whether PriceWatch saved the product. Check Products first, then reply ok to retry or cancel to stop.", draft);

    private static ChatReply Reply(string status, string text, ProductDraft? draft = null, string? notice = null,
        string operation = "create") => new(text, null, new ProductAction(status, draft, notice, operation));
}
