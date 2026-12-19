using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wigo.Services.Rules;

/// <summary>Một file chứng từ trong <see cref="OcrData"/>: kết quả AI đọc (nếu bộ đệm có) theo SHA-256 do SERVER tính.
/// Doc*: kết quả phân loại 'có phải chứng từ' (1w33), null nếu chưa kiểm.</summary>
public record OcrFileEntry(string Sha256, string Kind, string? FileName, string? ModelKey, bool Found,
    decimal? Amount = null, string? Date = null, string? Vendor = null, string? InvoiceNumber = null, int? Confidence = null,
    decimal? Subtotal = null, decimal? DiscountAmount = null, string? DiscountNote = null,
    decimal? AdjustmentsTotal = null,
    string? DocKind = null, double? DocOther = null, double? DocEvidence = null, bool? DocSuspicious = null);

/// <summary>Giá trị AI đọc, gộp từ các file (chứng từ hóa đơn trước, rồi chứng từ chuyển khoản; lấy giá trị không rỗng đầu tiên).</summary>
public record OcrAiValues(decimal? Amount = null, string? Date = null, string? Vendor = null, string? InvoiceNumber = null,
    decimal? Subtotal = null, decimal? DiscountAmount = null, decimal? AdjustmentsTotal = null);

/// <summary>Một dòng đối chiếu. <c>Match</c> null = không đủ dữ liệu để so.</summary>
public record OcrComparisonRow(string Field, string? Ai, string? Submitted, bool? Match);

/// <summary>Nội dung cột <c>Expense.OcrData</c> (JSON, camelCase). Mô tả ở docs/co-so-du-lieu.md.</summary>
public class OcrData
{
    /// <summary>1 = bản đầu (1w8); 2 = thêm tạm tính / giảm giá (1w21); 3 = thêm tổng điều chỉnh (1w29). Parse vẫn nhận bản 1 và 2.</summary>
    public int Version { get; set; } = 3;
    public DateTime CapturedAt { get; set; }
    public List<OcrFileEntry> Files { get; set; } = new();
    public OcrAiValues Ai { get; set; } = new();
    public List<OcrComparisonRow> Comparison { get; set; } = new();
    /// <summary>Trường AI đã điền nhưng người nộp sửa lại (chỉ để hiển thị, không dùng cho cảnh báo).</summary>
    public List<string> UserEditedFields { get; set; } = new();

    [JsonIgnore]
    public bool HasAiResult => Files.Any(f => f.Found);
    public OcrComparisonRow? Row(string field) => Comparison.FirstOrDefault(r => r.Field == field);
}

/// <summary>
/// Đối chiếu số liệu AI đọc từ chứng từ với số liệu người nộp ghi. Thuần, tĩnh, không DB.
/// Số tiền: khớp khi bằng đúng (không dung sai) số tiền của BẤT KỲ file nào có số tiền. Ngày: cùng ngày lịch.
/// Đơn vị bán: chuẩn hóa (bỏ dấu, chữ thường, gộp khoảng trắng) rồi bằng nhau hoặc chứa nhau.
/// Số hóa đơn: chuẩn hóa, bỏ ký tự không phải chữ/số và số 0 đứng đầu rồi so bằng.
/// </summary>
public static class OcrComparison
{
    public static readonly string[] Fields = { "amount", "date", "vendor", "invoiceNumber", "discount", "subtotal", "adjustmentsTotal" };

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// Các file chứng từ lệch số tiền nhau (1w9)? Trả mô tả (liệt kê số tiền từng file) hoặc null khi không lệch / chưa đủ dữ liệu.
    /// Có cả hóa đơn và chuyển khoản: mỗi số tiền chuyển khoản phải bằng tổng các hóa đơn hoặc bằng một hóa đơn (một lần chuyển có thể trả nhiều hóa đơn).
    /// Chỉ một loại: các số tiền phải bằng nhau. Cần tối thiểu 2 số tiền (file Found và Amount > 0).
    /// </summary>
    public static string? EvidenceAmountConflict(OcrData? data)
    {
        if (data == null) return null;
        var withAmount = data.Files.Where(f => f.Found && f.Amount is > 0).ToList();
        if (withAmount.Count < 2) return null;
        var inv = withAmount.Where(f => f.Kind != "transfer").ToList();
        var tr = withAmount.Where(f => f.Kind == "transfer").ToList();
        var vi = CultureInfo.GetCultureInfo("vi-VN");
        string Money(decimal v) => v.ToString("#,0", vi) + "₫";
        string Describe(IEnumerable<OcrFileEntry> fs) => string.Join(", ", fs.Select(f =>
            $"{(f.Kind == "transfer" ? "chuyển khoản" : "hóa đơn")} {(string.IsNullOrWhiteSpace(f.FileName) ? "(không tên)" : Wigo.Helpers.FileNames.ShortName(f.FileName))} {Money(f.Amount!.Value)}"));

        if (inv.Count > 0 && tr.Count > 0)
        {
            var sum = inv.Sum(f => f.Amount!.Value);
            var bad = tr.Where(t => t.Amount != sum && !inv.Any(i => i.Amount == t.Amount)).ToList();
            return bad.Count == 0 ? null
                : $"Số tiền chuyển khoản không bằng tổng hóa đơn ({Money(sum)}) cũng không bằng hóa đơn nào: {Describe(withAmount)}.";
        }
        return withAmount.Select(f => f.Amount).Distinct().Count() > 1
            ? $"Các {(tr.Count > 0 ? "chứng từ chuyển khoản" : "hóa đơn")} có số tiền khác nhau: {Describe(withAmount)}."
            : null;
    }

    /// <summary>Dựng <see cref="OcrData"/>; trả null khi không có file nào (giao dịch nhập tay).</summary>
    public static OcrData? Build(IReadOnlyList<OcrFileEntry> files, decimal? submittedAmount, DateTime? submittedDate,
        string? submittedVendor, string? submittedInvoice, IEnumerable<string>? editedFields, DateTime nowUtc,
        decimal? submittedDiscount = null, decimal? submittedSubtotal = null, decimal? submittedAdjustmentsTotal = null)
    {
        if (files.Count == 0) return null;
        var data = new OcrData { CapturedAt = nowUtc, Files = files.ToList() };
        data.UserEditedFields = (editedFields ?? Array.Empty<string>()).Where(f => Fields.Contains(f)).Distinct().ToList();
        var found = files.Where(f => f.Found).OrderBy(f => f.Kind == "invoice" ? 0 : 1).ToList(); // OrderBy ổn định
        if (found.Count == 0) return data;

        string? First(Func<OcrFileEntry, string?> pick) => found.Select(pick).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s))?.Trim();
        var amounts = found.Where(f => f.Amount is > 0).Select(f => f.Amount!.Value).ToList();
        data.Ai = new OcrAiValues(amounts.Count > 0 ? amounts[0] : null, First(f => f.Date), First(f => f.Vendor), First(f => f.InvoiceNumber),
            found.Select(f => f.Subtotal).FirstOrDefault(v => v is > 0), found.Select(f => f.DiscountAmount).FirstOrDefault(v => v is > 0),
            found.Select(f => f.AdjustmentsTotal).FirstOrDefault(v => v != null));

        // amount
        bool? amountMatch = amounts.Count == 0 || submittedAmount is not > 0 ? null : amounts.Contains(submittedAmount.Value);
        var aiAmountShown = amountMatch == true ? submittedAmount : data.Ai.Amount;
        data.Comparison.Add(new("amount", aiAmountShown?.ToString(CultureInfo.InvariantCulture), submittedAmount is > 0 ? submittedAmount.Value.ToString(CultureInfo.InvariantCulture) : null, amountMatch));

        // date
        var aiDate = ParseDate(data.Ai.Date);
        data.Comparison.Add(new("date", aiDate?.ToString("yyyy-MM-dd") ?? data.Ai.Date, submittedDate?.ToString("yyyy-MM-dd"),
            aiDate == null || submittedDate == null ? null : aiDate.Value.Date == submittedDate.Value.Date));

        // vendor
        var av = NormText(data.Ai.Vendor); var sv = NormText(submittedVendor);
        data.Comparison.Add(new("vendor", data.Ai.Vendor, NullIfBlank(submittedVendor),
            av.Length == 0 || sv.Length == 0 ? null : av == sv || av.Contains(sv) || sv.Contains(av)));

        // invoiceNumber
        var ai = NormInvoice(data.Ai.InvoiceNumber); var si = NormInvoice(submittedInvoice);
        data.Comparison.Add(new("invoiceNumber", data.Ai.InvoiceNumber, NullIfBlank(submittedInvoice),
            ai.Length == 0 || si.Length == 0 ? null : ai == si));
        // discount (so đúng, null khi một bên thiếu): chỉ cho dữ liệu kiểu cũ; có dữ liệu điều chỉnh (một trong hai bên) thì dòng adjustmentsTotal thay thế.
        var hasAdjustmentData = data.Ai.AdjustmentsTotal != null || submittedAdjustmentsTotal != null;
        if (!hasAdjustmentData)
        {
            var subDiscount = submittedDiscount is > 0 ? submittedDiscount : null;
            data.Comparison.Add(new("discount", data.Ai.DiscountAmount?.ToString(CultureInfo.InvariantCulture), subDiscount?.ToString(CultureInfo.InvariantCulture),
                data.Ai.DiscountAmount == null || subDiscount == null ? null : data.Ai.DiscountAmount == subDiscount));
        }
        // subtotal: tạm tính in trên hóa đơn (so đúng, null khi một bên thiếu)
        var subSubtotal = submittedSubtotal is > 0 ? submittedSubtotal : null;
        data.Comparison.Add(new("subtotal", data.Ai.Subtotal?.ToString(CultureInfo.InvariantCulture), subSubtotal?.ToString(CultureInfo.InvariantCulture),
            data.Ai.Subtotal == null || subSubtotal == null ? null : data.Ai.Subtotal == subSubtotal));
        // adjustmentsTotal: tổng các dòng điều chỉnh có dấu (giảm giá, phí, thuế cộng thêm…); so đúng, null khi một bên không có dữ liệu
        data.Comparison.Add(new("adjustmentsTotal", data.Ai.AdjustmentsTotal?.ToString(CultureInfo.InvariantCulture), submittedAdjustmentsTotal?.ToString(CultureInfo.InvariantCulture),
            data.Ai.AdjustmentsTotal == null || submittedAdjustmentsTotal == null ? null : data.Ai.AdjustmentsTotal == submittedAdjustmentsTotal));
        return data;
    }

    public static string Serialize(OcrData data) => JsonSerializer.Serialize(data, JsonOptions);

    /// <summary>JSON hỏng hoặc dữ liệu cũ → null, không bao giờ ném lỗi.</summary>
    public static OcrData? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var d = JsonSerializer.Deserialize<OcrData>(json, JsonOptions);
            if (d == null) return null;
            d.Files ??= new(); d.Comparison ??= new(); d.UserEditedFields ??= new(); d.Ai ??= new();
            return d;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException) { return null; }
    }

    public static DateTime? ParseDate(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim();
        if (s.Length >= 10 && DateTime.TryParseExact(s[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso)) return iso.Date;
        return DateTime.TryParse(s, CultureInfo.GetCultureInfo("vi-VN"), DateTimeStyles.None, out var d) ? d.Date : null;
    }

    private static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) || s.Trim() is "—" or "-" ? null : s.Trim();

    /// <summary>Chữ thường, bỏ dấu tiếng Việt, gộp khoảng trắng.</summary>
    public static string NormText(string? s)
    {
        s = NullIfBlank(s);
        if (s == null) return "";
        var sb = new StringBuilder();
        foreach (var ch in s.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(ch is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(ch));
        }
        return string.Join(' ', sb.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static string NormInvoice(string? s)
    {
        var t = new string(NormText(s).Where(char.IsLetterOrDigit).ToArray()).TrimStart('0');
        return t;
    }
}
