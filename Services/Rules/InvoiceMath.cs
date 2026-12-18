using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Wigo.Models;
using Wigo.ViewModels;

namespace Wigo.Services.Rules;

/// <summary>Một phát hiện của <see cref="InvoiceMath.Check"/>: mã máy đọc + câu tiếng Việt có số liệu.</summary>
public record InvoiceFinding(string Code, string Message);

/// <summary>
/// Toán hóa đơn tổng quát (1w29). Thuần, tĩnh, không DB.
/// Tổng dự kiến = Σ thành tiền các món + Σ các dòng điều chỉnh (có dấu; thuế "đã gồm trong giá" không cộng).
/// Dung sai chỉ dùng khi phép tính đi qua đơn giá (đơn giá ở form là thành tiền làm tròn / số lượng):
/// tối đa 1.000₫ và không quá tổng số lượng; các phép so còn lại phải bằng đúng.
/// </summary>
public static class InvoiceMath
{
    public const string CodeItemLine = "item_line_mismatch";
    public const string CodeItemDiscountSign = "item_discount_sign";
    public const string CodeSubtotal = "subtotal_mismatch";
    public const string CodeTotal = "total_mismatch";
    public const string CodeSubtotalTotal = "subtotal_total_mismatch";
    public const string CodeAdjustmentSign = "adjustment_sign";

    public const decimal MaxUnitPriceTolerance = 1000m;
    public const int MaxAdjustments = 30;

    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private static string M(decimal v) => v.ToString("#,0", Vi) + "₫";
    private static string Signed(decimal v) => (v < 0 ? "−" : "+") + M(Math.Abs(v));

    // ------------------------------------------------------------------ tính số

    /// <summary>Tiền món trước giảm giá riêng của món: số lượng × đơn giá.</summary>
    public static decimal GrossLine(WigoExpenseItem item) => item.Quantity * item.UnitPrice;

    /// <summary>Tổng giảm giá riêng của món (cộng giá trị tuyệt đối, vì số liệu là độ lớn dương).</summary>
    public static decimal ItemDiscounts(WigoExpenseItem item) => item.Discounts?.Sum(d => Math.Abs(d.Amount)) ?? 0m;

    /// <summary>Số lượng × đơn giá − giảm giá của món.</summary>
    public static decimal ComputedLine(WigoExpenseItem item) => GrossLine(item) - ItemDiscounts(item);

    /// <summary>Thành tiền của món: số in trên hóa đơn nếu có, không thì <see cref="ComputedLine"/>.</summary>
    public static decimal LineTotal(WigoExpenseItem item) => item.LineTotal ?? ComputedLine(item);

    public static decimal ItemsSubtotal(IEnumerable<WigoExpenseItem>? items) => items?.Sum(LineTotal) ?? 0m;

    /// <summary>Thuế "đã gồm trong giá" (Included null được coi là đã gồm) chỉ để thông tin, không cộng vào tổng.</summary>
    public static bool AffectsTotal(InvoiceAdjustment a) => !(a.Kind == AdjustmentKind.Tax && a.Included != false);

    public static decimal AdjustmentsTotal(IEnumerable<InvoiceAdjustment>? adjustments) =>
        adjustments?.Where(AffectsTotal).Sum(a => a.Amount) ?? 0m;

    public static decimal ExpectedTotal(IEnumerable<WigoExpenseItem>? items, IEnumerable<InvoiceAdjustment>? adjustments) =>
        ItemsSubtotal(items) + AdjustmentsTotal(adjustments);

    /// <summary>Số tiền giảm giá kiểu cũ (dương) = −Σ các dòng điều chỉnh loại giảm giá; null khi không có.</summary>
    public static decimal? LegacyDiscount(IEnumerable<InvoiceAdjustment>? adjustments)
    {
        var d = -(adjustments?.Where(a => a.Kind == AdjustmentKind.Discount).Sum(a => a.Amount) ?? 0m);
        return d > 0 ? d : null;
    }

    /// <summary>Ghi chú giảm giá kiểu cũ: nhãn các dòng giảm giá nối bằng "; ", tối đa 200 ký tự; null khi không có.</summary>
    public static string? LegacyDiscountNote(IEnumerable<InvoiceAdjustment>? adjustments)
    {
        var labels = (adjustments ?? Array.Empty<InvoiceAdjustment>()).Where(a => a.Kind == AdjustmentKind.Discount && !string.IsNullOrWhiteSpace(a.Label))
            .Select(a => a.Label!.Trim()).Distinct().ToList();
        if (labels.Count == 0) return null;
        var s = string.Join("; ", labels);
        return s.Length > 200 ? s[..200] : s;
    }

    /// <summary>Hóa đơn kiểu cũ (chỉ cột giảm giá) → một dòng điều chỉnh giảm giá; rỗng khi không có giảm giá.</summary>
    public static List<InvoiceAdjustment> FromLegacyDiscount(decimal? discountAmount, string? discountNote) =>
        discountAmount is > 0
            ? new() { new InvoiceAdjustment(AdjustmentKind.Discount, string.IsNullOrWhiteSpace(discountNote) ? "Giảm giá" : discountNote.Trim(), -discountAmount.Value) }
            : new();

    // ------------------------------------------------------------------ kiểm tra

    /// <summary>
    /// Các phát hiện về số liệu hóa đơn: (a) từng món, (b) tạm tính in trên hóa đơn so với tổng món, (c) tổng dự kiến so với số đã trả,
    /// (d) không có món nhưng có tạm tính: tạm tính + điều chỉnh so với số đã trả, (e) dòng điều chỉnh sai dấu.
    /// Chỉ-có-tên-món (mọi đơn giá 0 và không có thành tiền) coi như không có món.
    /// </summary>
    public static List<InvoiceFinding> Check(IReadOnlyList<WigoExpenseItem>? items, IReadOnlyList<InvoiceAdjustment>? adjustments,
        decimal? subtotalPrinted, decimal totalPaid)
    {
        var list = new List<InvoiceFinding>();
        var adj = adjustments ?? Array.Empty<InvoiceAdjustment>();
        var priced = (items ?? Array.Empty<WigoExpenseItem>()).Where(i => i.UnitPrice != 0 || i.LineTotal.HasValue).ToList();
        var adjTotal = AdjustmentsTotal(adj);
        string AdjPart() => adj.Any(AffectsTotal) ? $" {Signed(adjTotal)} (điều chỉnh)" : "";

        // (e) sai dấu
        foreach (var a in adj)
        {
            var label = string.IsNullOrWhiteSpace(a.Label) ? KindName(a.Kind) : a.Label!.Trim();
            if (a.Kind == AdjustmentKind.Discount && a.Amount > 0)
                list.Add(new(CodeAdjustmentSign, $"Dòng giảm giá “{label}” có số tiền dương ({Signed(a.Amount)}), phải là số âm."));
            else if ((a.Kind == AdjustmentKind.Fee || a.Kind == AdjustmentKind.Tax) && a.Amount < 0)
                list.Add(new(CodeAdjustmentSign, $"Dòng {KindName(a.Kind).ToLowerInvariant()} “{label}” có số tiền âm ({Signed(a.Amount)}), phải là số dương."));
        }

        if (priced.Count > 0)
        {
            // (a) từng món: số lượng × đơn giá − giảm giá so với thành tiền in trên hóa đơn
            foreach (var it in priced)
            {
                foreach (var d in it.Discounts ?? Array.Empty<InvoiceItemDiscount>())
                    if (d.Amount < 0)
                        list.Add(new(CodeItemDiscountSign, $"Món “{it.Name}”: giảm giá {M(Math.Abs(d.Amount))} ghi số âm (nhập số dương, hệ thống tự trừ)."));
                if (it.LineTotal is { } printed)
                {
                    var computed = ComputedLine(it);
                    var tol = Math.Min(MaxUnitPriceTolerance, Math.Abs((decimal)it.Quantity));
                    if (Math.Abs(computed - printed) > tol)
                        list.Add(new(CodeItemLine, $"Món “{it.Name}”: {it.Quantity} × {M(it.UnitPrice)}{(ItemDiscounts(it) > 0 ? $" − giảm {M(ItemDiscounts(it))}" : "")} = {M(computed)}, nhưng thành tiền ghi {M(printed)} (lệch {M(Math.Abs(computed - printed))})."));
                }
            }

            // Phép tính có đi qua đơn giá chỉ khi còn món chưa có thành tiền in sẵn.
            var viaPrice = priced.Where(i => i.LineTotal == null).ToList();
            var tolerance = viaPrice.Count == 0 ? 0m : Math.Min(MaxUnitPriceTolerance, viaPrice.Sum(i => Math.Abs((decimal)i.Quantity)));
            var itemsSum = ItemsSubtotal(priced);

            // (b) tạm tính in trên hóa đơn so với tổng thành tiền các món
            if (subtotalPrinted is > 0 && Math.Abs(itemsSum - subtotalPrinted.Value) > tolerance)
                list.Add(new(CodeSubtotal, $"Tạm tính ghi {M(subtotalPrinted.Value)}, nhưng tổng thành tiền các món là {M(itemsSum)} (lệch {M(Math.Abs(itemsSum - subtotalPrinted.Value))})."));

            // (c) tổng dự kiến so với số tiền đã trả
            var expected = itemsSum + adjTotal;
            if (Math.Abs(expected - totalPaid) > tolerance)
                list.Add(new(CodeTotal, $"Tổng các món {M(itemsSum)}{AdjPart()} = {M(expected)}, nhưng số tiền ghi là {M(totalPaid)} (lệch {M(Math.Abs(expected - totalPaid))})."));
        }
        else if (subtotalPrinted is > 0)
        {
            // (d) không có món: tạm tính + điều chỉnh so với số đã trả (so đúng)
            var expected = subtotalPrinted.Value + adjTotal;
            if (expected != totalPaid)
                list.Add(new(CodeSubtotalTotal, $"Tạm tính {M(subtotalPrinted.Value)}{AdjPart()} = {M(expected)}, nhưng số tiền ghi là {M(totalPaid)} (lệch {M(Math.Abs(expected - totalPaid))})."));
        }
        return list;
    }

    private static string KindName(string kind) => kind switch
    {
        AdjustmentKind.Discount => "Giảm giá",
        AdjustmentKind.Fee => "Phí",
        AdjustmentKind.Tax => "Thuế",
        _ => "Khoản khác",
    };

    // ------------------------------------------------------------------ JSON

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    /// <summary>Đọc cột AdjustmentsJson; JSON hỏng hoặc rỗng → danh sách rỗng, không bao giờ ném lỗi. Kết quả đã qua <see cref="Sanitize"/> nhẹ (kind hợp lệ).</summary>
    public static List<InvoiceAdjustment> ParseAdjustments(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try
        {
            var raw = JsonSerializer.Deserialize<List<InvoiceAdjustment>>(json, JsonOptions);
            return (raw ?? new()).Where(a => a != null).Select(a => a with { Kind = AdjustmentKind.Normalize(a.Kind) }).ToList();
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException) { return new(); }
    }

    /// <summary>Danh sách rỗng → null (cột để NULL).</summary>
    public static string? SerializeAdjustments(IReadOnlyCollection<InvoiceAdjustment>? adjustments) =>
        adjustments == null || adjustments.Count == 0 ? null : JsonSerializer.Serialize(adjustments, JsonOptions);

    /// <summary>
    /// Làm sạch dòng điều chỉnh người dùng/AI gửi: kind chữ thường (lạ → other), nhãn cắt 100 ký tự (rỗng → tên mặc định), số tiền làm tròn đồng,
    /// tỉ lệ trong [0, 100], Included chỉ giữ cho thuế (thiếu → true), bỏ dòng số tiền 0 (trừ thuế đã gồm trong giá), tối đa 30 dòng.
    /// KHÔNG đổi dấu: dòng sai dấu được giữ nguyên để <see cref="Check"/> báo.
    /// </summary>
    public static List<InvoiceAdjustment> Sanitize(IEnumerable<InvoiceAdjustment>? adjustments)
    {
        var result = new List<InvoiceAdjustment>();
        foreach (var a in adjustments ?? Array.Empty<InvoiceAdjustment>())
        {
            if (a == null) continue;
            var kind = AdjustmentKind.Normalize(a.Kind);
            var amount = Math.Round(a.Amount);
            if (amount == 0 && !(kind == AdjustmentKind.Tax && a.Included != false)) continue;
            var label = a.Label?.Trim();
            if (string.IsNullOrEmpty(label)) label = KindName(kind);
            if (label.Length > 100) label = label[..100];
            decimal? rate = a.Rate is { } r && r >= 0 && r <= 100 ? Math.Round(r, 2) : null;
            bool? included = kind == AdjustmentKind.Tax ? (a.Included ?? true) : null;
            result.Add(new InvoiceAdjustment(kind, label, amount, rate, included));
            if (result.Count >= MaxAdjustments) break;
        }
        return result;
    }
}
