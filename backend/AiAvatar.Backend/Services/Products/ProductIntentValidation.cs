using System.Text.RegularExpressions;
using AiAvatar.Backend.Models;

namespace AiAvatar.Backend.Services.Products;

internal static class ProductIntentValidation
{
    private static readonly Regex Numbers = new(
        """
        (?:(?<![+\-\d])(?<sign>[+-])\s* | (?<![a-z0-9.,+-]))
        (?<percent>百分之)?
        (?<number>
            \d+(?:[.,]\d+)?
            | (?<![一二两三四五六七八九十百千万])[一二两三四五六七八九十](?![一二两三四五六七八九十百千万])
            | \b(?:one|two|three|four|five|six|seven|eight|nine|ten)\b
        )
        (?:\s*(?<percent>[%％]|percent\b))?
        """, RegexOptions.IgnorePatternWhitespace | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Reject unsupported suggestions as a whole. A model cannot supply a URL, ID or confirmation.
    internal static ProductDraft? Apply(ProductIntent intent, string text, ProductDraft basis)
    {
        // A percentage cannot be dropped or reinterpreted as a new absolute price.
        if (intent.TargetPrice?.Operation is not ("increase_percentage" or "decrease_percentage") &&
            Numbers.Matches(text).Any(match => match.Groups["percent"].Success)) return null;

        var draft = basis;
        if (intent.Name is { } name && name != basis.Name)
        {
            var index = text.IndexOf(name, StringComparison.OrdinalIgnoreCase);
            if (index < 0 || !ProductParser.ValidName(name)) return null;
            draft = draft with { Name = text.Substring(index, name.Length).Trim() };
        }
        if (intent.TargetPrice is { } price)
        {
            var value = Resolve(price, text, basis.TargetPrice, price: true);
            if (value is null) return null;
            draft = draft with { TargetPrice = value };
        }
        if (intent.Quantity is { } quantity)
        {
            var value = Resolve(quantity, text, basis.Quantity, price: false);
            if (value is null) return null;
            draft = draft with { Quantity = value };
        }
        if (intent.Currency is { } currency)
        {
            var code = ProductParser.NormalizeCurrency(currency);
            if (code != basis.Currency && (!Regex.IsMatch(code, "^[A-Z]{3}$") || code == "AND" || !HasCurrency(text, code)))
                return null;
            draft = draft with { Currency = code };
        }
        if (intent.Unit is { } unit && unit != basis.Unit)
        {
            if (unit.Length is 0 or > 80 || !unit.All(char.IsLetter)
                || !text.Contains(unit, StringComparison.OrdinalIgnoreCase)) return null;
            draft = draft with { Unit = unit };
        }
        return draft;
    }

    private static bool HasCurrency(string text, string code) =>
        Regex.Matches(text, @"(?<![a-z])(?:[a-z]{3}|kr)(?![a-z])|[$€£]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            .Any(token => ProductParser.NormalizeCurrency(token.Value) == code);

    private static decimal? Resolve(ProductChange change, string text, decimal? current, bool price)
    {
        var max = price ? 10_000_000_000m : 10_000_000m;
        if (change.Operation is "double" or "half")
        {
            var marker = change.Operation == "double" ? @"\bdouble\b|翻倍|加倍|两倍" : @"\b(?:half|halve)\b|减半|一半";
            if (current is null || !Regex.IsMatch(text, marker, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return null;
            return CheckedResult(change.Operation == "double" ? current.Value * 2 : current.Value / 2, max);
        }

        if (string.IsNullOrWhiteSpace(change.Value)) return null;
        var percentage = change.Operation is "increase_percentage" or "decrease_percentage";
        var raw = change.Value.Trim();
        if (percentage) raw = raw.TrimEnd('%', '％');
        if (!price) raw = raw.TrimEnd('个', '件');
        var amount = ParseLiteral(raw, max);
        if (amount is not decimal value || !HasOperand(text, change.Operation, value, percentage)) return null;
        if (change.Operation == "set") return value;
        if (current is not decimal prior) return null;

        // Only these operations can change an existing amount. Never accept a model-computed total.
        return (price, change.Operation) switch
        {
            (true, "increase_percentage") => CheckedResult(prior * (1 + value / 100m), max),
            (true, "decrease_percentage") => CheckedResult(prior * (1 - value / 100m), max),
            (false, "increase") => CheckedResult(prior + value, max),
            (false, "decrease") => CheckedResult(prior - value, max),
            _ => null,
        };
    }

    private static decimal? CheckedResult(decimal value, decimal max)
    {
        value = decimal.Round(value, 4, MidpointRounding.AwayFromZero);
        return value is >= 0.0001m && value <= max ? value : null;
    }

    private static bool HasOperand(string text, string operation, decimal value, bool percentage)
    {
        foreach (Match match in Numbers.Matches(text))
        {
            if (match.Groups["percent"].Success != percentage ||
                ParseLiteral(match.Groups["number"].Value, 10_000_000_000m) != value) continue;

            // Bind the sign to this operand, not to a different edit elsewhere in the message.
            var sign = match.Groups["sign"].Value;
            if (sign == "+" && operation is not ("increase" or "increase_percentage")) continue;
            if (sign == "-" && operation is not ("decrease" or "decrease_percentage")) continue;
            return true;
        }
        return false;
    }

    private static decimal? ParseLiteral(string literal, decimal max) => literal.ToLowerInvariant() switch
    {
        "one" or "一" => 1,
        "two" or "两" or "二" => 2,
        "three" or "三" => 3,
        "four" or "四" => 4,
        "five" or "五" => 5,
        "six" or "六" => 6,
        "seven" or "七" => 7,
        "eight" or "八" => 8,
        "nine" or "九" => 9,
        "ten" or "十" => 10,
        _ => ProductParser.ReadNumber(literal, max),
    };
}
