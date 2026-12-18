namespace Wigo.Models;

/// <summary>Loại dòng điều chỉnh của hóa đơn (lưu dạng chữ thường trong <c>ExpenseInvoice.AdjustmentsJson</c>).</summary>
public static class AdjustmentKind
{
    public const string Discount = "discount";
    public const string Fee = "fee";
    public const string Tax = "tax";
    public const string Other = "other";

    public static bool IsValid(string? kind) => kind is Discount or Fee or Tax or Other;

    /// <summary>Chuẩn hóa về chữ thường; loại lạ hoặc rỗng thành <see cref="Other"/>.</summary>
    public static string Normalize(string? kind)
    {
        var k = kind?.Trim().ToLowerInvariant();
        return IsValid(k) ? k! : Other;
    }
}

/// <summary>
/// Một dòng điều chỉnh tổng tiền của hóa đơn (voucher, phí dịch vụ, vận chuyển, VAT, làm tròn…).
/// <see cref="Amount"/> CÓ DẤU theo ảnh hưởng lên tổng: giảm giá ≤ 0, phí ≥ 0, thuế ≥ 0, loại khác tùy ý.
/// <see cref="Rate"/> là phần trăm in trên hóa đơn (5 = 5%). <see cref="Included"/> chỉ có nghĩa với thuế:
/// true = VAT đã nằm trong giá (dòng thông tin, KHÔNG cộng vào tổng); null được coi là true.
/// </summary>
public record InvoiceAdjustment(string Kind, string? Label, decimal Amount, decimal? Rate = null, bool? Included = null);

/// <summary>Giảm giá trên một món: <see cref="Amount"/> là số DƯƠNG, trừ khỏi thành tiền của món.</summary>
public record InvoiceItemDiscount(string? Label, decimal Amount);
