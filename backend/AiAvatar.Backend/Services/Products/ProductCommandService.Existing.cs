using System.Globalization;
using AiAvatar.Backend.Models;

namespace AiAvatar.Backend.Services.Products;

public sealed partial class ProductCommandService
{
    private async Task<ChatReply?> TryStartProductRequestAsync(string message, CancellationToken token)
    {
        if (generator is not IProductRequestExtractor extractor) return null;
        var intent = await extractor.ExtractRequestAsync(ProductParser.WithoutLinks(message, "[URL]"), token);
        if (intent is not { Operation: "search" or "create" or "change" or "delete" }) return null;

        var proposal = intent.Operation is "create" or "change"
            ? new ProductProposal(message, new(intent.Name, intent.TargetPrice, intent.Currency), intent.ReplaceUrl)
            : null;
        if (intent.Operation == "create")
            return ReviewCreation(ProductParser.ApplyProposal(proposal!)!);

        var query = intent.Query?.Trim();
        const string missingProduct = "Include the product name, model or store in your request.";
        if (query is null || query.Length is 0 or > 200 || query.Any(char.IsControl) || !query.Any(char.IsLetterOrDigit))
            return Reply("invalid", missingProduct, operation: intent.Operation);

        // The selected product ID comes from the database, never from a model-supplied argument.
        var terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var source = ProductParser.WithoutLinks(message);
        if (terms.Any(term => !source.Contains(term, StringComparison.OrdinalIgnoreCase))) return null;
        // Common connectors between a product name and the store are not catalog terms.
        var archivedOnly = intent.ArchivedOnly && (intent.Operation is "search" or "delete")
            && source.Contains("archived", StringComparison.OrdinalIgnoreCase);
        var keywords = terms.Where((term, index) =>
            (!archivedOnly || !term.Equals("archived", StringComparison.OrdinalIgnoreCase))
            && (index == 0 || index == terms.Length - 1
                || term.ToLowerInvariant() is not ("at" or "from" or "on" or "in" or "by" or "the")));
        return await SearchAsync(intent.Operation, string.Join(" ", keywords), 1, token, proposal, archivedOnly);
    }

    private async Task<ChatReply> SearchAsync(string operation, string query, int page, CancellationToken token,
        ProductProposal? proposal = null, bool archivedOnly = false)
    {
        if (query.Length is 0 or > 200 || query.Any(char.IsControl) || !query.Any(char.IsLetterOrDigit))
            return Reply("invalid", "Include 1 to 200 characters of product or store keywords.", operation: operation);
        var selection = await priceWatch.SearchAsync(operation, query, page, token, archivedOnly);
        if (selection is null)
            return Reply("invalid", "I can't search PriceWatch. Start both local services with npm run dev and try again.", operation: operation);
        if (selection.Items.Length == 0)
        {
            const string hint = "Try asking again with a different product name, model or store.";
            return Reply("invalid", $"No matching {(operation == "change" ? "active " : "")}products. {hint}", operation: operation);
        }
        if (operation == "search") return SearchResults(selection);
        if (selection is { Page: 1, HasNext: false, Items: [var product] })
            return ReviewSelectedProduct(operation, product, proposal);

        return Choices(operation, selection, proposal, Guid.NewGuid());
    }

    private static ChatReply SearchResults(ProductSelection selection)
    {
        var lines = selection.Items.Select(item =>
            item.Name + (item.ArchivedAt is null ? "" : " · Archived") + "\n" +
            $"Store: {item.Store ?? "—"}\nURL: {item.Url ?? "—"}\n" +
            $"Current price: {DisplayPrice(item.CurrentPrice, item.Currency)}\n" +
            $"Target price: {DisplayPrice(item.TargetPrice, item.Currency)}");
        var more = selection.HasNext ? "\n\nReply next for more." : "";
        return new(string.Join("\n\n", lines) + more, null,
            new ProductAction("results", Operation: "search", Selection: selection));
    }

    private static string DisplayPrice(decimal? amount, string currency) =>
        amount is null ? "—" : FormattableString.Invariant($"{amount:0.####} {currency}");

    private static ChatReply Choices(string operation, ProductSelection selection, ProductProposal? proposal,
        Guid selectionId, string? notice = null)
    {
        var lines = selection.Items.Select((item, index) =>
            $"{index + 1}. {item.Name} · {item.Store ?? "No store"} · {Price(item.TargetPrice, item.Currency)}" +
            (item.ArchivedAt is null ? "" : " · Archived") + $"\n   {item.Url ?? item.Id}");
        var more = selection.HasNext ? " Reply next for more." : "";
        var text = $"Which product do you want to {operation}?\n{string.Join("\n", lines)}\n" +
            $"Reply with a number from 1 to {selection.Items.Length} or cancel.{more}";
        return new(notice is null ? text : notice + "\n" + text, null,
            new ProductAction("selecting", Operation: operation, Selection: selection, Proposal: proposal, SelectionId: selectionId));
    }

    private async Task<ChatReply> HandleExistingAsync(ChatRequest request, ProductAction action,
        bool confirm, CancellationToken token)
    {
        var operation = action.Operation;
        var message = request.Message.Trim();
        if (action.Selection is { } selection)
        {
            var selectionId = action.SelectionId ?? Guid.NewGuid();
            if (action.SelectionId is Guid expected && request.VisibleProductId is { } shownSelection
                && shownSelection != expected.ToString())
                return Choices(operation, selection, action.Proposal, selectionId,
                    "The candidate list changed. Review it and select a product again.");
            if (selection.HasNext && message.Equals("next", StringComparison.OrdinalIgnoreCase))
                return await SearchAsync(operation, selection.Query, selection.Page + 1, token, action.Proposal, selection.ArchivedOnly);
            if (!int.TryParse(message, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                || index < 1 || index > selection.Items.Length)
                return Choices(operation, selection, action.Proposal, selectionId);
            return ReviewSelectedProduct(operation, selection.Items[index - 1], action.Proposal);
        }

        var original = action.Original!;
        var draft = action.Draft!;
        if (confirm && action.Status == "preview")
        {
            if (request.VisibleProductId is { } visible && visible != draft.Id.ToString())
                return Review(operation, original, draft, "The preview changed. Review it and confirm again.");

            token.ThrowIfCancellationRequested();
            var result = operation == "delete"
                ? await priceWatch.DeleteAsync(original, CancellationToken.None)
                : await priceWatch.ChangeAsync(original, draft, CancellationToken.None);
            ChatReply reply = result switch
            {
                ProductSaved when operation == "delete" => Reply("deleted", $"Permanently deleted {original.Name}.", operation: operation),
                ProductSaved => new($"Updated {draft.Name}.", null, new ProductAction("changed", draft, Operation: operation, Original: original)),
                ProductUnavailable => Review(operation, original, draft, "I can't access PriceWatch. Start both local services and try again."),
                ProductRejected => Reply("invalid", "The product changed, disappeared or the details were rejected. Ask again to get the latest product details.", operation: operation),
                ProductOutcomeUnknown => Reply("unknown", "I couldn't verify the result. Check Products before trying again.", operation: operation),
            };
            return reply with { ProductSubmissionAttempted = true };
        }

        if (operation == "delete" || confirm) return Review(operation, original, draft);
        var edited = await ProductParser.ParseAsync(message, draft, DraftExtractor(request), token);
        if (edited is null || edited == draft || (edited.Url is null && draft.Url is not null)
            || (edited.TargetPrice is null && draft.TargetPrice is not null))
            return Review(operation, original, draft, "No changes applied. Check the name, price, currency or URL and try again.");

        return Review(operation, original, edited with { Id = Guid.NewGuid() });
    }

    private static string Price(decimal? target, string currency) =>
        target is null ? $"No target ({currency})" : DisplayPrice(target, currency);

    private static ChatReply ReviewSelectedProduct(string operation, TrackedProduct product, ProductProposal? proposal)
    {
        var initial = product.AsDraft(Guid.NewGuid());
        if (operation != "change" || proposal is null)
            return Review(operation, product, initial);

        var applied = ProductParser.ApplyProposal(proposal, initial);
        return Review(operation, product, applied ?? initial,
            applied is null ? "I couldn't apply the requested changes. Send the details to change." : null);
    }

    private static ChatReply Review(string operation, TrackedProduct original, ProductDraft draft, string? notice = null)
    {
        var editing = operation == "change" && original.AsDraft(draft.Id) == draft;
        var heading = operation == "delete" ? "Permanently delete" : "Change";
        var instructions = operation == "delete"
            ? "This permanently removes the product, price history, scrape results and alerts. This cannot be undone.\nReply yes or ok to delete, or cancel."
            : editing
                ? "What should change? Send name: New name, price 40, currency EUR or a new product URL. Reply cancel to stop."
                : "Reply yes or ok to save these changes, send another edit or reply cancel.";
        var text = $"{heading} {original.Name} ({original.Store ?? "No store"})" +
            (original.ArchivedAt is null ? "" : " · Archived") +
            $"\nName: {draft.Name}\nURL: {draft.Url ?? "-"}\nStore: {draft.Store ?? "-"}\nTarget price: {Price(draft.TargetPrice, draft.Currency)}\n{instructions}";
        return new(notice is null ? text : notice + "\n" + text, null,
            new ProductAction(editing ? "editing" : "preview", draft, notice, operation, Original: original));
    }
}
