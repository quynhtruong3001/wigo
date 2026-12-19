using Wigo.Helpers;

namespace Wigo.ViewModels;

/// <summary>Link nộp chứng từ ngắn hạn, dạng hiển thị trên trang Chia sẻ và trang in (1w1 đợt E).</summary>
public class WigoSubmitLink
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public int? MaxSubmissions { get; set; }
    public int? MaxPerPhone { get; set; }
    public decimal? MaxAmount { get; set; }
    public List<string> AllowedCategories { get; set; } = new();
    public int UseCount { get; set; }
    public DateTime? RevokedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedByName { get; set; }
    /// <summary>active | expired | exhausted | revoked</summary>
    public string State { get; set; } = "active";
    public string StateLabel => State switch { "active" => "Đang hiệu lực", "expired" => "Đã hết hạn", "exhausted" => "Đã hết lượt", _ => "Đã thu hồi" };
    public string ExpiresText => (State == "expired" ? "Hết hạn " : "Đến hết ") + ExpiresAt.ToString("dd/MM/yyyy");
    public string UsesText => MaxSubmissions == null ? $"{UseCount} lần nộp" : $"{UseCount}/{MaxSubmissions} lần nộp";
    /// <summary>Các giới hạn tùy chọn, mỗi mục một cụm ngắn (rỗng = không giới hạn thêm).</summary>
    public List<string> LimitTexts
    {
        get
        {
            var list = new List<string>();
            if (MaxPerPhone != null) list.Add($"tối đa {MaxPerPhone} lần/số điện thoại");
            if (MaxAmount != null) list.Add($"tối đa {WigoUi.Money(MaxAmount.Value)}/giao dịch");
            if (AllowedCategories.Count > 0) list.Add("hạng mục: " + string.Join(", ", AllowedCategories));
            return list;
        }
    }
}

/// <summary>Dữ liệu trang /g/{token} cho người ngoài; chỉ lộ tên dự án, nhãn và hạng mục được phép khi link còn hiệu lực.</summary>
public class WigoGuestLinkVm
{
    public string Token { get; set; } = string.Empty;
    /// <summary>active | invalid (không có / đã thu hồi) | expired | exhausted | closed (dự án dừng nhận chứng từ)</summary>
    public string State { get; set; } = "invalid";
    public int LinkId { get; set; }
    public int ProjectId { get; set; }
    public string? ProjectName { get; set; }
    public string? Label { get; set; }
    public DateTime ExpiresAt { get; set; }
    public decimal? MaxAmount { get; set; }
    /// <summary>Rỗng = mọi hạng mục của dự án.</summary>
    public List<string> AllowedCategories { get; set; } = new();
}

/// <summary>Trang "tham gia dự án" khi thành viên mở link nộp dài hạn nhưng chưa thuộc dự án (1w1 đợt E).</summary>
public class WigoSubmitJoinVm
{
    public int ProjectId { get; set; }
    public string? ProjectName { get; set; }
    /// <summary>ready | pending | blocked | closed (dự án dừng nhận) | invalid</summary>
    public string State { get; set; } = "invalid";
}

/// <summary>Form của người ngoài: các trường chung của <see cref="WigoSubmitInput"/> (kể cả nơi nhận hoàn tiền) cộng thông tin người nộp.</summary>
public class GuestSubmitInput : WigoSubmitInput
{
    public string? GuestName { get; set; }
    public string? GuestPhone { get; set; }
}

/// <summary>Ngữ cảnh người ngoài truyền vào <c>IWigoUiService.SubmitAsync</c>: thông tin đã kiểm tra và hai hàm giữ chỗ / trả chỗ của link.</summary>
public class GuestSubmitContext
{
    public int LinkId { get; set; }
    public string LinkLabel { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string BankBin { get; set; } = string.Empty;
    public string BankName { get; set; } = string.Empty;
    public string AccountNumber { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public string? QrUrl { get; set; }
    /// <summary>Kiểm tra giới hạn của link (số tiền, hạng mục, số lần/số điện thoại) rồi giữ một lượt; trả lỗi hoặc null.</summary>
    public Func<decimal, string?, Task<string?>> Reserve { get; set; } = (_, _) => Task.FromResult<string?>(null);
    /// <summary>true sau khi Reserve thành công (nơi gọi trả lượt nếu việc nộp sau đó không thành).</summary>
    public bool Reserved { get; set; }
}

/// <summary>Thông tin nhận hoàn tiền và các lần hoàn của một giao dịch cần hoàn (người ngoài hoặc thành viên ứng trước).</summary>
public class WigoRefund
{
    public int ExpenseId { get; set; }
    public bool IsGuest { get; set; }
    public string? LinkLabel { get; set; }
    public string Name { get; set; } = string.Empty;
    public string BankName { get; set; } = string.Empty;
    public string? BankBin { get; set; }
    public string AccountNumberMasked { get; set; } = string.Empty;
    public string? AccountName { get; set; }
    public bool HasQr { get; set; }
    /// <summary>Chỉ có giá trị khi người gọi có quyền duyệt (WigoRoles.CanApprove).</summary>
    public string? AccountNumberFull { get; set; }
    public string? Phone { get; set; }
    /// <summary>waiting | partial | done | on_hold | not_ready | rejected | none (xem <see cref="RefundRules"/>).</summary>
    public string Status { get; set; } = RefundRules.None;
    public string StatusLabel => RefundRules.Label(Status);
    public string StatusBadgeClass => RefundRules.BadgeClass(Status);
    public decimal Amount { get; set; }
    public decimal Refunded { get; set; }
    public decimal Remaining { get; set; }
    /// <summary>Người xem có quyền duyệt, giao dịch đã duyệt, còn phải hoàn, không tạm giữ, có đủ ngân hàng + số tài khoản.</summary>
    public bool CanRecord { get; set; }
    /// <summary>Chỉ có khi <see cref="CanRecord"/>: payload VietQR để quét chuyển khoản.</summary>
    public string? QrPayload { get; set; }
    public string TransferNote { get; set; } = string.Empty;
    public List<WigoRefundPayment> History { get; set; } = new();
}
