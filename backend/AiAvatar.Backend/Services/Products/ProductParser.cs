using System.Globalization;
using System.Text.RegularExpressions;
using AiAvatar.Backend.Models;

namespace AiAvatar.Backend.Services.Products;

internal static class ProductParser
{
    private static Regex Pattern(string pattern) => new(pattern,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

    internal static readonly Regex Command = Pattern(@"^\s*newitem\s*[:：]\s*");
    private static readonly Regex Links = Pattern(@"https?://[^\s<>""，。；]+");
    private static readonly Regex WhiteSpace = Pattern(@"\s+");
    private const string Number = @"[+-]?\d+(?:[.,]\d+)?";
    private const string Set = @"\s*(?:is\b|to\b|改成|改为|换成|换为|设为|调到|降到|是|为|[:：=])?\s*";
    private const string Currency = @"(?:sek|kr|usd|eur|gbp|cny|rmb|dkk|nok|jpy|cad|aud|chf|hkd|[$€£])";
    private const string Amount = @"(?<value>" + Number + @")(?!\d|[.,]\d|[%％])";
    private static readonly Regex Target = Pattern(
        @"(?:(?<![a-z])(?:target(?:\s+price)?|price)(?![a-z])|(?:目标)?价格?|售价)" + Set
        + @"(?<currency>" + Currency + @")?\s*" + Amount + @"\s*(?<currency>" + Currency + @"|(?!and)(?-i:[A-Z]{3})(?![a-z]))?");
    private static readonly Regex Money = Pattern(
        @"(?<![a-z0-9.,+-])" + Amount + @"\s*(?<currency>" + Currency + @")(?![a-z])");
    private static readonly Regex LastNumber = Pattern(@"(?:^|\s)" + Amount + @"\s*$");
    private static readonly Regex Quantity = Pattern(
        @"(?:(?<![a-z])(?:qty|quantity)(?![a-z])|数量)" + Set + Amount + @"\s*(?<unit>kg|ml|pcs?|items?|packs?|g|l|个|件)?(?![a-z])");
    private static readonly Regex Count = Pattern(
        @"(?<![\w.,])(?:×\s*" + Amount + @"|" + Amount + @"\s*(?<unit>pcs?|items?|packs?|个|件))(?![a-z])");
    private static readonly Regex Unit = Pattern(@"(?:\bunit\b|单位)" + Set + @"(?<unit>[\p{L}]+)");
    private static readonly Regex CurrencyField = Pattern(@"(?:\bcurrency\b|货币|币种)" + Set + @"(?<currency>[a-z]{3}\b|kr\b|[$€£])");
    private static readonly Regex Name = Pattern(@"(?:(?<![a-z])(?:product\s+)?name(?![a-z])|商品名(?:称|字)?|名称|名字|叫做?)" + Set + @"(.+)$");
    private static readonly Regex ModelNumber = Pattern(@"\b(?:rtx|gtx|rx|iphone|ipad|galaxy|pixel|model|series|pro)\s*$");
    private static readonly Regex RequestPrefix = Pattern(
        @"^(?:(?:please\s+)?(?:track|add|watch)\s+(?:(?:my|this|the)\s+)?|(?:请)?(?:帮我)?(?:添加|跟踪|追踪))");
    private static readonly Regex Prose = Pattern(@"^(?:please\b|i (?:want|need|would)\b|can you\b|track\b|帮我|请帮|我想|我要|把|请|麻烦|这个|给我|想要|能否|希望|how about\b|could you\b)|翻倍|减半|太贵|改成|换成|不变|，|\b(?:double|halve|instead)\b");
    private static readonly Regex InvalidPrice = Pattern(@"(?<![a-z])(?:target(?:\s+price)?|price)(?![a-z])|目标价|价格");
    private static readonly Regex InvalidQuantity = Pattern(@"(?<![a-z])(?:qty|quantity)(?![a-z])|数量");

    private static readonly Regex[] PricePatterns = [Target, Money, LastNumber];
    private static readonly Regex SimpleName = Pattern(@"^[\p{L}\d][\p{L}\d.'_-]*(?: [\p{L}\d.'_-]+){0,4}$");
    private static readonly Regex Adjustment = Pattern(
        @"^(?:(?<price>target price|price|目标价|价格)\s*(?<sign>[+-])\s*(?<value>\d+(?:[.,]\d+)?)\s*[%％]"
        + @"|(?:qty|quantity|数量)\s*(?<sign>[+-])\s*(?<value>\d+(?:[.,]\d+)?))$");
    private static readonly Regex UnsafeFallback = Pattern(
        @"[%％]|百分之|翻倍|减半|增加|减少|加上|减掉|多买|少买|不要|别改|不变|\b(?:not|never|don't|keep|without)\b|\b(?:percent|increase|decrease|add|remove|more|less|fewer|double|halve)\b|(?:数量|qty|quantity)\s*[+-]");

    internal static async Task<ProductDraft?> ParseAsync(string input, ProductDraft? previous,
        IProductIntentExtractor? extractor, CancellationToken token)
    {
        var text = WhiteSpace.Replace(input.Trim(), " ");
        var links = Links.Matches(text);
        if (links.Count > 1) return null;
        var basis = previous ?? new ProductDraft(Guid.NewGuid());
        if (links.Count == 1)
        {
            var url = links[0].Value;
            var store = StoreName(url);
            basis = basis with { Url = store is null ? null : url, Store = store };
        }

        // Do not feed URL digits to either numeric parser or ask the model to reproduce a link.
        var fields = Links.Replace(text, " ").Trim();
        var adjustment = Adjustment.Match(fields);
        if (adjustment.Success && links.Count == 0)
        {
            if (previous is null) return null;
            var direction = adjustment.Groups["sign"].Value == "+" ? "increase" : "decrease";
            var change = adjustment.Groups["price"].Success
                ? new ProductIntent(TargetPrice: new(direction + "_percentage", adjustment.Groups["value"].Value))
                : new ProductIntent(Quantity: new(direction, adjustment.Groups["value"].Value));
            return ProductIntentValidation.Apply(change, fields, previous) ?? previous;
        }

        if (links.Count == 0 && previous is null && !text.Any(char.IsLetterOrDigit)) return null;
        if (IsSimple(fields, previous, links.Count == 1))
            return ParseRules(fields, basis, previous is null);

        // A conversational turn is interpreted as one request. Never commit a subset of a
        // failed relative edit (e.g. interpreting "add 2" as "set quantity to 2").
        var intent = extractor is null ? null :
            await extractor.ExtractAsync(Links.Replace(text, "[URL]"), previous, token);
        if (intent == new ProductIntent()) return previous;
        if (intent is not null)
        {
            var relative = intent.TargetPrice is { Operation: not "set" } || intent.Quantity is { Operation: not "set" };
            if (previous is null && relative) return null;
            var applied = ProductIntentValidation.Apply(intent, fields, basis);
            if (applied is not null) return applied;
            if (relative) return previous;
        }
        if (UnsafeFallback.IsMatch(fields)) return previous;
        return ParseRules(fields, basis, previous is null);
    }

    private static bool IsSimple(string text, ProductDraft? previous, bool hasLink)
    {
        if (text.Length == 0) return true;
        if (UnsafeFallback.IsMatch(text) || RequestPrefix.IsMatch(text)) return false;
        if (previous is not null && hasLink) return false;

        // A single complete field, or a short product name followed by one price.
        static bool Whole(Match match, string input) => match.Success && match.Length == input.Length;
        if (Whole(Unit.Match(text), text) || Whole(CurrencyField.Match(text), text) ||
            Whole(Quantity.Match(text), text) || Whole(Count.Match(text), text)) return true;
        if (Whole(Target.Match(text), text)) return true;
        if (Prose.IsMatch(text)) return false;
        var name = Name.Match(text);
        if (Whole(name, text) && SimpleName.IsMatch(name.Groups[1].Value)) return true;
        foreach (var pattern in PricePatterns)
        {
            var match = pattern.Match(text);
            if (Whole(match, text)) return true;
            if (previous is null && hasLink && match.Success && match.Index + match.Length == text.Length &&
                SimpleName.IsMatch(text[..match.Index].Trim())) return true;
        }
        return (previous is { Name: null } || (previous is null && hasLink)) && SimpleName.IsMatch(text);
    }

    private static ProductDraft? ParseRules(string text, ProductDraft draft, bool isNew)
    {
        var hadName = draft.Name is not null;
        // Remove recognized fields before considering the remaining text as a name.
        Match Take(Regex pattern)
        {
            var match = pattern.Match(text);
            if (match.Success) text = text.Remove(match.Index, match.Length).Insert(match.Index, " ");
            return match;
        }

        var unit = Take(Unit);
        var currency = Take(CurrencyField);
        var quantity = Take(Quantity);
        if (!quantity.Success) quantity = Take(Count);
        if (quantity.Success)
            draft = draft with { Quantity = ReadNumber(quantity, 10_000_000m) };
        if (!quantity.Success && draft.Quantity is null && LastNumber.Match(text.Trim()) is { Success: true, Index: 0 })
            draft = draft with { Quantity = ReadNumber(Take(LastNumber), 10_000_000m) };
        var unitText = unit.Success ? unit.Groups["unit"].Value : quantity.Groups["unit"].Value;
        if (unitText.Length is > 0 and <= 80) draft = draft with { Unit = unitText };

        var price = Take(Target);
        if (!price.Success) price = Take(Money);
        if (!price.Success && LastNumber.Match(text) is { Success: true } last
            && !ModelNumber.IsMatch(text[..last.Index]) && (!hadName || string.IsNullOrWhiteSpace(text[..last.Index])))
            price = Take(LastNumber);
        if (price.Success)
            draft = draft with { TargetPrice = ReadNumber(price, 10_000_000_000m) };
        var code = (currency.Success ? currency : price).Groups["currency"].Value.ToUpperInvariant();
        if (code.Length > 0) draft = draft with { Currency = NormalizeCurrency(code) };

        var name = Name.Match(text);
        var candidate = (name.Success ? name.Groups[1].Value : text).Trim(' ', ',', '，', ':', '：', ';', '"', '“', '”');
        candidate = RequestPrefix.Replace(candidate, "").Trim();
        var prose = Prose.IsMatch(candidate) || InvalidPrice.IsMatch(candidate) || InvalidQuantity.IsMatch(candidate);
        var explicitName = name.Success && name.Index == 0;
        if (isNew && draft.Url is null && !price.Success && !name.Success && !prose)
        {
            return null;
        }

        if ((explicitName || !hadName) && !prose && ValidName(candidate))
            draft = draft with { Name = candidate };
        return draft;
    }

    internal static bool ValidName(string value) =>
        value.Length is > 0 and <= 500 && value.Any(char.IsLetterOrDigit) && !value.Any(char.IsControl)
        && !value.Contains("://") && !value.Contains('?') && !value.Contains('？');

    internal static string NormalizeCurrency(string value) => value.ToUpperInvariant() switch
    {
        "KR" => "SEK", "$" => "USD", "€" => "EUR", "£" => "GBP", "RMB" => "CNY", var code => code,
    };

    private static decimal? ReadNumber(Match match, decimal max) => ReadNumber(match.Groups["value"].Value, max);

    internal static decimal? ReadNumber(string raw, decimal max) =>
        decimal.TryParse(raw.Replace(',', '.'), NumberStyles.AllowDecimalPoint |
            NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
        && value >= 0.0001m && value <= max && decimal.Round(value, 4) == value ? value : null;

    private static string? StoreName(string url)
    {
        if (url.Length > 2048 || url.Contains('\\') || url.Any(char.IsControl)
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https") || !uri.IsDefaultPort || uri.UserInfo.Length != 0
            || uri.HostNameType != UriHostNameType.Dns || uri.IsLoopback)
            return null;
        var labels = uri.IdnHost.TrimEnd('.').ToLowerInvariant().Split('.');
        if (labels.Length < 2 || labels[^1] is "localhost" or "local" or "internal" or "lan"
            || labels[^1].Length < 2 || labels.Any(label => label.Length is 0 or > 63 || label.Contains('_')))
            return null;
        var suffix = labels[^2] + "." + labels[^1];
        var offset = suffix is "co.uk" or "org.uk" or "com.au" or "co.jp" or "com.cn" or "co.nz" ? 3 : 2;
        return labels.Length < offset ? null : labels[^offset];
    }
}
