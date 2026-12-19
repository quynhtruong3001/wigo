namespace Wigo.Helpers;

using Wigo.Models.Enums;

/// <summary>Trạng thái hoàn tiền của một giao dịch (1w30). Luật thuần, không DB.</summary>
public static class RefundRules
{
    public const string None = "none";          // chi bằng tiền quỹ, không cần hoàn
    public const string NotReady = "not_ready"; // chờ duyệt: chỉ hoàn sau khi giao dịch được ghi nhận
    public const string Rejected = "rejected";  // giao dịch bị từ chối, không hoàn
    public const string Waiting = "waiting";    // đã duyệt, chưa hoàn đồng nào
    public const string Partial = "partial";    // đã hoàn một phần
    public const string Done = "done";          // đã hoàn đủ
    public const string OnHold = "on_hold";     // người nộp bị vô hiệu hóa trong dự án: tạm giữ

    public static string Status(bool needsRefund, ExpenseStatus status, decimal amount, decimal refunded, bool submitterDisabled)
    {
        if (!needsRefund) return None;
        if (refunded > 0 && refunded >= amount) return Done;
        if (submitterDisabled) return OnHold;
        if (refunded == 0 && status == ExpenseStatus.Rejected) return Rejected;
        if (refunded == 0 && status != ExpenseStatus.Recorded) return NotReady;
        if (refunded > 0) return Partial;
        return Waiting;
    }

    public static decimal Remaining(decimal amount, decimal refunded) => Math.Max(0, amount - refunded);

    /// <summary>Còn việc cho người duyệt: chờ hoàn hoặc hoàn một phần (không tính tạm giữ).</summary>
    public static bool IsOpen(string status) => status is Waiting or Partial;

    public static string Label(string status) => status switch
    {
        None => "Chi bằng tiền quỹ",
        NotReady => "Chờ duyệt",
        Rejected => "Không hoàn",
        Waiting => "Chờ hoàn",
        Partial => "Hoàn một phần",
        Done => "Đã hoàn",
        OnHold => "Tạm giữ",
        _ => "—"
    };

    public static string BadgeClass(string status) => status switch
    {
        Done => "border-[#bbdfd1] bg-success-soft text-success",
        Waiting or Partial => "border-[#efcf8f] bg-warning-soft text-warning",
        OnHold or Rejected => "border-[#eabfc3] bg-danger-soft text-destructive",
        _ => "border-[#ddd8cf] bg-[#f3f1ed] text-[#625c53]"
    };

    /// <summary>Nội dung chuyển khoản điền sẵn trong mã QR.</summary>
    public static string TransferNote(int expenseId) => $"WIGO HOAN GD-{expenseId}";
}
