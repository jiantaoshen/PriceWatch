using System.Text.RegularExpressions;
using AiAvatar.Backend.Models;

namespace AiAvatar.Backend.Services.Products;

internal static class ProductIntentValidation
{
    private static readonly Regex Numbers = new(
        """
        (?:(?<![+\-\d])(?<sign>[+-])\s* | (?<![a-z0-9.,+-]))
        (?<number>
            \d+(?:[.,]\d+)?
            | \b(?:one|two|three|four|five|six|seven|eight|nine|ten)\b
        )
        (?:\s*(?<percent>%|percent\b))?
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
            var value = Resolve(price, text, basis.TargetPrice);
            if (value is null) return null;
            draft = draft with { TargetPrice = value };
        }
        if (intent.Currency is { } currency)
        {
            var code = ProductParser.NormalizeCurrency(currency);
            if (code != basis.Currency && (!Regex.IsMatch(code, "^[A-Z]{3}$") || code == "AND" || !HasCurrency(text, code)))
                return null;
            draft = draft with { Currency = code };
        }
        return draft;
    }

    private static bool HasCurrency(string text, string code) =>
        Regex.Matches(text, @"(?<![a-z])(?:[a-z]{3}|kr)(?![a-z])|[$€£]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            .Any(token => ProductParser.NormalizeCurrency(token.Value) == code);

    private static decimal? Resolve(ProductChange change, string text, decimal? current)
    {
        if (change.Operation is "double" or "half")
        {
            var marker = change.Operation == "double" ? @"\bdouble\b" : @"\b(?:half|halve)\b";
            if (current is null || !Regex.IsMatch(text, marker, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return null;
            return CheckedResult(change.Operation == "double" ? current.Value * 2 : current.Value / 2);
        }

        if (string.IsNullOrWhiteSpace(change.Value)) return null;
        var percentage = change.Operation is "increase_percentage" or "decrease_percentage";
        var raw = change.Value.Trim();
        if (percentage) raw = raw.TrimEnd('%');
        var amount = ParseLiteral(raw);
        if (amount is not decimal value || !HasOperand(text, change.Operation, value, percentage)) return null;
        if (change.Operation == "set") return value;
        if (current is not decimal prior) return null;

        // Only these operations can change an existing amount. Never accept a model-computed total.
        return change.Operation switch
        {
            "increase_percentage" => CheckedResult(prior * (1 + value / 100m)),
            "decrease_percentage" => CheckedResult(prior * (1 - value / 100m)),
            _ => null,
        };
    }

    private static decimal? CheckedResult(decimal value)
    {
        value = decimal.Round(value, 4, MidpointRounding.AwayFromZero);
        return value is >= 0.0001m && value <= 10_000_000_000m ? value : null;
    }

    private static bool HasOperand(string text, string operation, decimal value, bool percentage)
    {
        foreach (Match match in Numbers.Matches(text))
        {
            if (match.Groups["percent"].Success != percentage ||
                ParseLiteral(match.Groups["number"].Value) != value) continue;

            // Bind the sign to this operand, not to a different edit elsewhere in the message.
            var sign = match.Groups["sign"].Value;
            if (sign == "+" && operation != "increase_percentage") continue;
            if (sign == "-" && operation != "decrease_percentage") continue;
            return true;
        }
        return false;
    }

    private static decimal? ParseLiteral(string literal) => literal.ToLowerInvariant() switch
    {
        "one" => 1,
        "two" => 2,
        "three" => 3,
        "four" => 4,
        "five" => 5,
        "six" => 6,
        "seven" => 7,
        "eight" => 8,
        "nine" => 9,
        "ten" => 10,
        _ => ProductParser.ReadNumber(literal),
    };
}
