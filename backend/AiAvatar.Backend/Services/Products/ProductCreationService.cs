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

        var answer = request.Message.Trim().TrimEnd('.', '!', '。', '！', ',', '，').Trim().ToLowerInvariant();
        if (answer is "no" or "n" or "cancel" or "stop" or "never mind" or "don't create"
            or "不" or "不要" or "取消" or "算了" or "不用了" or "停止" or "不创建")
            return Reply("cancelled", previous?.Status == "retry"
                ? "已停止重试。上次提交的结果未知，请先检查 Products。"
                : "已取消，没有创建商品。");

        var confirm = answer is "yes" or "y" or "ok" or "okay" or "sure" or "confirm" or "create"
            or "create it" or "go ahead" or "do it" or "好" or "好的" or "可以" or "可" or "行"
            or "确认" or "确定" or "创建" or "是" or "是的" or "确认创建";
        // Browser replies identify the exact preview on screen. Another tab may have edited it.
        var stale = confirm && pending is not null && request.VisibleProductId is { } visible
            && visible != pending.Id.ToString();
        if (confirm && !stale && pending is not null && previous?.Status is "preview" or "retry")
        {
            // Once submitted, finish recording the outcome even if the browser disconnects.
            token.ThrowIfCancellationRequested();
            var result = await priceWatch.CreateAsync(pending, CancellationToken.None);
            const string unavailable = "无法连接或访问 PriceWatch。请用 npm run dev 启动两个本地服务，再回复 ok。";
            var reply = result switch
            {
                ProductCreated => Reply("created", $"已创建商品 {pending.Name}。", pending),
                // A failed retry cannot disprove a previous write whose response was lost.
                _ when previous.Status == "retry" => Unconfirmed(pending),
                ProductRejected => Rejected(pending),
                ProductUnavailable => Reply("preview", unavailable, pending, unavailable),
                ProductOutcomeUnknown => Unconfirmed(pending),
            };
            return reply with { ProductSubmissionAttempted = true };
        }
        if (previous?.Status == "retry")
            return Reply("retry", "上次提交的结果未知。请回复 ok 重试原商品，或取消后检查 Products。", pending);

        var notice = stale ? "草稿已更新，请检查最新预览并重新确认。"
            : command.Success && pending is not null ? "已替换之前的草稿。" : null;
        string WithNotice(string message) => notice is null ? message : notice + "\n" + message;
        var draft = confirm ? pending : await ProductParser.ParseAsync(
            request.Message[command.Length..], command.Success ? null : pending, generator as IProductIntentExtractor, token);
        if (draft is null)
            return Reply("invalid", WithNotice("你提供的信息不足，无法创建商品。请提供商品链接、名称和目标价格。\n例如 newitem: https://example.se Notebook target price is 20"));

        if (previous?.Status == "invalid" && pending is not null && pending == draft)
            return Rejected(pending);
        if (previous?.Status is "preview" or "invalid" && pending != draft && !command.Success)
            draft = draft with { Id = Guid.NewGuid() };

        var question = draft switch
        {
            { Url: null } => "请提供有效的商品链接（http 或 https）。",
            { Name: null } => "这个商品叫什么名字？",
            { TargetPrice: null } => "目标价格是多少？请提供正数，例如 20 kr。",
            { Quantity: null } => "商品数量是多少？请提供正数，例如 qty 2。",
            _ => null,
        };
        if (question is not null) return Reply("incomplete", WithNotice(question), draft);

        if (!confirm && !command.Success && draft == pending)
            notice = "预览没有变化。请确保价格和数量都大于 0。可以用 price -20% 或 qty +2 调整，用 price 40 kr 或 qty 2 直接设置。";

        var currency = draft.Currency == "SEK" ? "kr" : draft.Currency;
        var preview = FormattableString.Invariant($"""
            Create:
            Name: {draft.Name}
            URL: {draft.Url}
            Store: {draft.Store}
            Target price: {draft.TargetPrice:0.####} {currency}
            Quantity: {draft.Quantity:0.####} {(draft.Quantity != 1 && draft.Unit == "item" ? "items" : draft.Unit)}
            Unit price: {draft.UnitPrice:0.######} {currency}
            Tracking: On
            """);
        return Reply("preview", WithNotice(preview) + "\n回复 yes、ok 或「可以」确认，或回复「取消」。", draft, notice);
    }

    private static ChatReply Rejected(ProductDraft draft) =>
        Reply("invalid", "PriceWatch 拒绝了商品信息。请修改商品链接、名称或价格后重新确认，或回复取消。", draft);

    private static ChatReply Unconfirmed(ProductDraft draft) =>
        Reply("retry", "无法确认 PriceWatch 是否已保存。请先检查 Products，回复 ok 重试同一件商品，或回复取消停止重试。", draft);

    private static ChatReply Reply(string status, string text, ProductDraft? draft = null, string? notice = null) =>
        new(text, null, new ProductAction(status, draft, notice));
}
