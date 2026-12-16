using System.Globalization;
using System.Text;

namespace Wigo.Services.Rules;

public static class OcrScoring
{
    public static bool? AmountCorrect(decimal? expected, decimal? actual) => expected == null
        ? null : actual != null && decimal.Round(actual.Value, 0) == expected.Value;

    public static bool? DateCorrect(DateOnly? expected, string? actual) => expected == null ? null
        : DateOnly.TryParseExact(actual?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var date) && date == expected;

    public static string NormalizeText(string? s)
    {
        var result = new StringBuilder();
        var space = false;
        foreach (var c in (s ?? "").ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c))
            {
                if (space && result.Length > 0) result.Append(' ');
                result.Append(c);
                space = false;
            }
            else space = true;
        }
        return result.ToString();
    }

    public static bool? MerchantCorrect(string? expected, string? actual)
    {
        if (string.IsNullOrWhiteSpace(expected)) return null;
        var e = NormalizeText(expected);
        var a = NormalizeText(actual);
        var shorter = e.Length <= a.Length ? e : a;
        var longer = e.Length <= a.Length ? a : e;
        return a == e || shorter.Length >= 5 && longer.Contains(shorter, StringComparison.Ordinal);
    }

    public static string NormalizeInvoice(string? s) => new string((s ?? "")
        .Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray()).TrimStart('0');

    public static bool? InvoiceCorrect(string? expected, string? actual)
    {
        if (string.IsNullOrWhiteSpace(expected)) return null;
        var e = NormalizeInvoice(expected);
        return e.Length > 0 && e == NormalizeInvoice(actual);
    }
}
