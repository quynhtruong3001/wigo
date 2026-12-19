using System.Globalization;
using System.Text;
using Wigo.Models;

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

    /// <summary>Đáp án 0 = hóa đơn không giảm giá: model không đọc giảm giá cũng tính đúng. Null = không chấm.</summary>
    public static bool? DiscountCorrect(decimal? expected, decimal? actual) => expected == null
        ? null : decimal.Round(actual ?? 0, 0) == expected.Value;

    /// <summary>Tạm tính đúng khi làm tròn bằng đáp án; model không đọc được tạm tính thì sai. Null = không chấm.</summary>
    public static bool? SubtotalCorrect(decimal? expected, decimal? actual) => expected == null
        ? null : actual != null && decimal.Round(actual.Value, 0) == expected.Value;

    /// <summary>Kết quả chấm một danh sách: số dòng đúng khớp được, số dòng đáp án, số dòng model đọc thừa.</summary>
    public sealed record ListScore(int Matched, int Expected, int Extra)
    {
        public bool AllCorrect => Matched == Expected && Extra == 0;
    }

    /// <summary>Sai số tiền tối đa (đồng) khi so khớp một dòng, cho phép lệch làm tròn.</summary>
    private const decimal Tolerance = 1m;

    /// <summary>
    /// Chấm các dòng điều chỉnh, không phụ thuộc thứ tự, không chấm nhãn: mỗi dòng đáp án ghép một-một (tham lam)
    /// với một dòng model đọc cùng loại và số tiền có dấu lệch không quá 1 đồng. Dòng thuế "đã gồm trong giá"
    /// so như mọi dòng khác (loại + số tiền như lưu), không xét cờ Included. Null khi không có đáp án.
    /// </summary>
    public static ListScore? ScoreAdjustments(IReadOnlyList<(string Kind, decimal Amount)>? expected,
        IReadOnlyList<InvoiceAdjustment>? actual)
    {
        if (expected == null) return null;
        var pool = (actual ?? Array.Empty<InvoiceAdjustment>())
            .Select(a => (Kind: AdjustmentKind.Normalize(a.Kind), a.Amount)).ToList();
        var matched = 0;
        foreach (var e in expected)
        {
            var i = pool.FindIndex(a => a.Kind == AdjustmentKind.Normalize(e.Kind) && Math.Abs(a.Amount - e.Amount) <= Tolerance);
            if (i < 0) continue;
            pool.RemoveAt(i);
            matched++;
        }
        return new ListScore(matched, expected.Count, pool.Count);
    }

    /// <summary>Thành tiền của món model đọc: LineTotal nếu có, không thì số lượng × đơn giá − giảm giá món.</summary>
    public static decimal ActualLineTotal(OcrLineItem item) => item.LineTotal
        ?? item.Quantity * item.UnitPrice - (item.Discounts?.Sum(d => Math.Abs(d.Amount)) ?? 0m);

    /// <summary>Chấm các món (không chấm tên): ghép một-một tham lam theo cùng số lượng và thành tiền lệch không quá 1 đồng.</summary>
    public static ListScore? ScoreItems(IReadOnlyList<(int Quantity, decimal LineTotal)>? expected, IReadOnlyList<OcrLineItem>? actual)
    {
        if (expected == null) return null;
        var pool = (actual ?? Array.Empty<OcrLineItem>()).Select(i => (i.Quantity, Total: ActualLineTotal(i))).ToList();
        var matched = 0;
        foreach (var e in expected)
        {
            var i = pool.FindIndex(a => a.Quantity == e.Quantity && Math.Abs(a.Total - e.LineTotal) <= Tolerance);
            if (i < 0) continue;
            pool.RemoveAt(i);
            matched++;
        }
        return new ListScore(matched, expected.Count, pool.Count);
    }

    private static readonly System.Text.Json.JsonSerializerOptions JsonOptions = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString,
    };

    private sealed record ExpectedAdjustmentJson(string? Kind, decimal Amount);
    private sealed record ExpectedItemJson(int Quantity, decimal LineTotal);

    /// <summary>Đọc ExpectedAdjustmentsJson; null hoặc JSON hỏng thì trả null (không chấm), không ném lỗi.</summary>
    public static List<(string Kind, decimal Amount)>? ParseExpectedAdjustments(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<List<ExpectedAdjustmentJson>>(json, JsonOptions)?
                .Where(a => a != null).Select(a => (AdjustmentKind.Normalize(a.Kind), a.Amount)).ToList();
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or NotSupportedException) { return null; }
    }

    /// <summary>Đọc ExpectedItemsJson; null hoặc JSON hỏng thì trả null (không chấm).</summary>
    public static List<(int Quantity, decimal LineTotal)>? ParseExpectedItems(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<List<ExpectedItemJson>>(json, JsonOptions)?
                .Where(i => i != null).Select(i => (i.Quantity, i.LineTotal)).ToList();
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or NotSupportedException) { return null; }
    }

    public sealed record RedactionBox(string Kind, double X, double Y, double W, double H);
    private sealed record ExpectedRedactionJson(string? Kind, double X, double Y, double W, double H);

    /// <summary>Đọc ExpectedRedactionsJson; null hoặc JSON hỏng thì trả null (không chấm); [] = ảnh không có thông tin nhạy cảm.</summary>
    public static List<RedactionBox>? ParseExpectedRedactions(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<List<ExpectedRedactionJson>>(json, JsonOptions)?
                .Where(b => b != null && b.Kind != null).Select(b => new RedactionBox(b.Kind!, b.X, b.Y, b.W, b.H)).ToList();
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or NotSupportedException) { return null; }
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
