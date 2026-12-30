using System.Globalization;
using System.Text.RegularExpressions;
using AiAvatar.Backend.Models;

namespace AiAvatar.Backend.Services.Products;

internal static class ProductParser
{
    private static Regex Pattern(string pattern) => new(pattern,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

    private static readonly Regex Links = Pattern(@"https?://[^\s<>""]+");
    private static readonly Regex WhiteSpace = Pattern(@"\s+");
    private const string Number = @"[+-]?\d+(?:[.,]\d+)?";
    private const string Set = @"\s*(?:is\b|to\b|[:=])?\s*";
    private const string Currency = @"(?:sek|kr|usd|eur|gbp|cny|rmb|dkk|nok|jpy|cad|aud|chf|hkd|[$€£])";
    private const string Amount = @"(?<value>" + Number + @")(?!\d|[.,]\d|%)";
    private const string PriceLabel = @"(?<![a-z])(?:target(?:\s+price)?|price)(?![a-z])";
    private static readonly Regex Target = Pattern(
        PriceLabel + Set
        + @"(?<currency>" + Currency + @")?\s*" + Amount + @"\s*(?<currency>" + Currency + @"|(?!and)(?-i:[A-Z]{3})(?![a-z]))?");
    private static readonly Regex Money = Pattern(
        @"(?<![a-z0-9.,+-])" + Amount + @"\s*(?<currency>" + Currency + @")(?![a-z])");
    private static readonly Regex LastNumber = Pattern(@"(?:^|\s)" + Amount + @"\s*$");
    private static readonly Regex CurrencyField = Pattern(@"\bcurrency\b" + Set + @"(?<currency>[a-z]{3}\b|kr\b|[$€£])");
    private static readonly Regex Name = Pattern(@"(?<![a-z])(?:product\s+)?name(?![a-z])" + Set + @"(.+)$");
    private static readonly Regex ModelNumber = Pattern(@"\b(?:rtx|gtx|rx|iphone|ipad|galaxy|pixel|model|series|pro)\s*$");
    private static readonly Regex RequestPrefix = Pattern(
        @"^(?:please\s+)?(?:track|add|watch)\s+(?:(?:my|this|the)\s+)?");
    private static readonly Regex Prose = Pattern(@"^(?:please|i (?:want|need|would)|can you|track|how about|could you)\b|\b(?:double|halve|instead)\b");
    private static readonly Regex InvalidPrice = Pattern(PriceLabel);

    private static readonly Regex[] PricePatterns = [Target, Money, LastNumber];
    private static readonly Regex SimpleName = Pattern(@"^[\p{L}\d][\p{L}\d.'_-]*(?: [\p{L}\d.'_-]+){0,4}$");
    private static readonly Regex Adjustment = Pattern(
        @"^(?:target price|price)\s*(?<sign>[+-])\s*(?<value>\d+(?:[.,]\d+)?)\s*%$");
    private static readonly Regex UnsafeFallback = Pattern(
        @"%|\b(?:not|never|don't|keep|without|percent|increase|decrease|add|remove|more|less|fewer|double|halve)\b");

    internal static string WithoutLinks(string input, string replacement = " ") => Links.Replace(input, replacement);

    internal static ProductDraft? ApplyProposal(ProductProposal proposal, ProductDraft? selected = null)
    {
        var basis = selected ?? new ProductDraft(Guid.NewGuid());
        var text = WhiteSpace.Replace(proposal.Text.Trim(), " ");
        if (selected is null || proposal.ReplaceUrl)
        {
            var links = Links.Matches(text);
            // A link inside a sentence can be followed by punctuation that separates the next field.
            string? url = null;
            if (links.Count == 1)
            {
                var match = links[0];
                url = match.Index + match.Length < text.Length ? match.Value.TrimEnd(',', '.', ';') : match.Value;
            }
            if (url is not null && StoreName(url) is { } store)
                basis = basis with { Url = url, Store = store };
            else if (selected is not null)
                return null;
        }

        var draft = ProductIntentValidation.Apply(proposal.Fields, WithoutLinks(text), basis);
        return draft ?? (selected is null ? basis : null);
    }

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
            var operation = adjustment.Groups["sign"].Value == "+" ? "increase_percentage" : "decrease_percentage";
            var change = new ProductIntent(TargetPrice: new(operation, adjustment.Groups["value"].Value));
            return ProductIntentValidation.Apply(change, fields, previous) ?? previous;
        }

        if (links.Count == 0 && previous is null && !text.Any(char.IsLetterOrDigit)) return null;
        if (IsSimple(fields, previous, links.Count == 1))
            return ParseRules(fields, basis, previous is null);

        // Never reinterpret a failed relative edit as an absolute price.
        var intent = extractor is null ? null :
            await extractor.ExtractAsync(Links.Replace(text, "[URL]"), previous, token);
        if (intent == new ProductIntent()) return previous;
        if (intent is not null)
        {
            var relative = intent.TargetPrice is { Operation: not "set" };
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
        if (Whole(CurrencyField.Match(text), text)) return true;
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

        var currency = Take(CurrencyField);
        var price = Take(Target);
        if (!price.Success) price = Take(Money);
        if (!price.Success && LastNumber.Match(text) is { Success: true } last
            && !ModelNumber.IsMatch(text[..last.Index]) && (!hadName || string.IsNullOrWhiteSpace(text[..last.Index])))
            price = Take(LastNumber);
        if (price.Success)
            draft = draft with { TargetPrice = ReadNumber(price.Groups["value"].Value) };
        var code = (currency.Success ? currency : price).Groups["currency"].Value.ToUpperInvariant();
        if (code.Length > 0) draft = draft with { Currency = NormalizeCurrency(code) };

        var name = Name.Match(text);
        var candidate = (name.Success ? name.Groups[1].Value : text).Trim(' ', ',', ':', ';', '"', '“', '”');
        candidate = RequestPrefix.Replace(candidate, "").Trim();
        var prose = Prose.IsMatch(candidate) || InvalidPrice.IsMatch(candidate);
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
        && !value.Contains("://") && !value.Contains('?');

    internal static string NormalizeCurrency(string value) => value.ToUpperInvariant() switch
    {
        "KR" => "SEK", "$" => "USD", "€" => "EUR", "£" => "GBP", "RMB" => "CNY", var code => code,
    };

    internal static decimal? ReadNumber(string raw) =>
        decimal.TryParse(raw.Replace(',', '.'), NumberStyles.AllowDecimalPoint |
            NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
        && value >= 0.0001m && value <= 10_000_000_000m && decimal.Round(value, 4) == value ? value : null;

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
