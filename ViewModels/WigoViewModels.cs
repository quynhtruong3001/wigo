using Wigo.Models.Enums;

namespace Wigo.ViewModels;

// View models for the screens ported from the tranbaoanh app.
// Shapes follow lib/demo-types.ts so the Razor views can mirror the React components 1:1.

public class WigoCategory
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Total { get; set; }
    public decimal Spent { get; set; }
    public string Color { get; set; } = "#5f31a8";
    public int Percent => Total > 0 ? (int)Math.Round(Spent / Total * 100) : 0;
}

public class WigoFundingSource
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal Spent { get; set; }
}

public record WigoImpact(string Icon, string Value, string Label);

public class WigoProject
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Organization { get; set; } = "Nhóm Nắng Ấm";
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public DateTime CreatedDate { get; set; }
    public decimal Budget { get; set; }
    public decimal Received { get; set; }
    public decimal Spent { get; set; }
    /// <summary>"active" | "preparing" | "archived"</summary>
    public string Status { get; set; } = "active";
    public ProjectStatus RawStatus { get; set; }
    public bool PublicEnabled { get; set; }
    public bool ListedOnOrgPage { get; set; }
    /// <summary>Mã link công khai của cổng minh bạch (/p/{token}).</summary>
    public string? PublicToken { get; set; }
    /// <summary>Các phần của cổng bị ẩn, cách nhau bởi dấu phẩy; null = hiện tất cả.</summary>
    public string? PortalHiddenSections { get; set; }
    public bool IsSectionShown(string key) => Wigo.Helpers.PortalSections.IsShown(PortalHiddenSections, key);
    public bool SubmissionsOpen { get; set; }
    public int PendingCount { get; set; }
    public int NeedsMoreCount { get; set; }
    public int UnresolvedCount => PendingCount + NeedsMoreCount;
    public int RecordedCount { get; set; }
    public DateTime? ArchivedAt { get; set; }
    public string? Location { get; set; }
    public string? ImpactNote { get; set; }
    public List<WigoImpact> Impact { get; set; } = new();
    public List<WigoCategory> Categories { get; set; } = new();
    public List<WigoFundingSource> FundingSources { get; set; } = new();
    public decimal ApprovalThreshold { get; set; } = 5_000_000;

    public bool IsArchived => Status == "archived";
    public string StartText => StartDate?.ToString("dd/MM/yyyy") ?? CreatedDate.ToString("dd/MM/yyyy");
    public string EndText => EndDate?.ToString("dd/MM/yyyy") ?? "—";
    public string Period => $"{StartText} — {EndText}";
    public string ArchivedText => ArchivedAt?.ToString("dd/MM/yyyy") ?? EndText;
    public string Initials => string.Concat(Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => char.ToUpperInvariant(w[0])));
}

/// <summary>
/// Một món trên hóa đơn. 1w29: <see cref="Discounts"/> là giảm giá riêng của món (số dương, trừ khỏi thành tiền), <see cref="VatRate"/> là % VAT
/// (thông tin), <see cref="LineTotal"/> là thành tiền in trên hóa đơn sau giảm giá (null = tự tính số lượng × đơn giá − giảm giá, xem <c>InvoiceMath</c>).
/// <see cref="Total"/> vẫn là số lượng × đơn giá (trước giảm giá) cho các màn hình cũ.
/// </summary>
public record WigoExpenseItem(string Name, int Quantity, decimal UnitPrice,
    IReadOnlyList<Wigo.Models.InvoiceItemDiscount>? Discounts = null, decimal? VatRate = null, decimal? LineTotal = null)
{
    public decimal Total => Quantity * UnitPrice;
}

/// <summary>Một hóa đơn của giao dịch (bảng ExpenseInvoices).</summary>
public class WigoInvoice
{
    public int Id { get; set; }
    /// <summary>Null = dòng chuyển từ dữ liệu cũ, chưa tách tệp theo hóa đơn.</summary>
    public string? FileUrl { get; set; }
    public string? FileName { get; set; }
    public string? Vendor { get; set; }
    public string? TaxCode { get; set; }
    public string? InvoiceSymbol { get; set; }
    public string? InvoiceNumber { get; set; }
    public DateTime? InvoiceDate { get; set; }
    public List<WigoExpenseItem> Items { get; set; } = new();
    /// <summary>Tạm tính in trên hóa đơn (AI đọc), không phải tổng các món.</summary>
    public decimal? Subtotal { get; set; }
    /// <summary>Các dòng điều chỉnh có dấu (1w29, nguồn sự thật).</summary>
    public List<Wigo.Models.InvoiceAdjustment> Adjustments { get; set; } = new();
    /// <summary>Lý do người nộp ghi khi số tiền nộp khác số tiền AI đọc.</summary>
    public string? AmountEditReason { get; set; }
    public decimal Amount { get; set; }
    public Wigo.Services.Rules.OcrData? Ocr { get; set; }
}

/// <summary>Một ảnh chuyển khoản của giao dịch (bảng ExpenseTransfers).</summary>
public class WigoTransfer
{
    public int Id { get; set; }
    public string FileUrl { get; set; } = string.Empty;
    public string? FileSha256 { get; set; }
    public string? FileName { get; set; }
    /// <summary>Số tiền AI đọc từ ảnh; null = chưa đọc được.</summary>
    public decimal? Amount { get; set; }
    public DateTime? TransferDate { get; set; }
    /// <summary>Người chuyển / người nhận in trên ảnh (null = không có).</summary>
    public string? SenderName { get; set; }
    public string? SenderAccount { get; set; }
    public string? SenderBank { get; set; }
    public string? ReceiverName { get; set; }
    public string? ReceiverAccount { get; set; }
    public string? ReceiverBank { get; set; }
    public bool HasParties => !string.IsNullOrWhiteSpace(SenderName) || !string.IsNullOrWhiteSpace(SenderAccount) || !string.IsNullOrWhiteSpace(SenderBank)
        || !string.IsNullOrWhiteSpace(ReceiverName) || !string.IsNullOrWhiteSpace(ReceiverAccount) || !string.IsNullOrWhiteSpace(ReceiverBank);
    public string? DocKind { get; set; }
    public double? DocOther { get; set; }
    public double? DocEvidence { get; set; }
    public bool? DocSuspicious { get; set; }
}

public class WigoExpense
{
    public int Id { get; set; }
    public string Code => ExpenseCode(Id);
    public static string ExpenseCode(int id) => $"UII-{id:D4}";
    public int ProjectId { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Submitter { get; set; } = string.Empty;
    public string Payer { get; set; } = string.Empty;
    /// <summary>Hoạt động người nộp chọn khi gửi; null khi không có.</summary>
    public string? Activity { get; set; }
    /// <summary>Always positive (the React app keeps sign in <see cref="IsIncome"/>).</summary>
    public decimal Amount { get; set; }
    public bool IsIncome { get; set; }
    /// <summary>Ngày dùng để hiển thị/sắp xếp: ngày cuối của các hóa đơn (DateTo), thiếu thì ngày trên chứng từ hoặc ngày nộp.</summary>
    public DateTime TransactionDate { get; set; }
    /// <summary>Khoảng ngày hóa đơn (giờ địa phương); null với dữ liệu chưa có.</summary>
    public DateTime? DateFrom { get; set; }
    public DateTime? DateTo { get; set; }
    /// <summary>Hóa đơn của giao dịch; rỗng nếu không nạp (<c>Include</c>) hoặc giao dịch không có.</summary>
    public List<WigoInvoice> Invoices { get; set; } = new();
    public List<WigoTransfer> Transfers { get; set; } = new();
    public DateTime SubmittedAt { get; set; }
    public string Category { get; set; } = string.Empty;
    public string FundingSource { get; set; } = string.Empty;
    public string Vendor { get; set; } = string.Empty;
    public string InvoiceNumber { get; set; } = string.Empty;
    public ExpenseStatus Status { get; set; }
    /// <summary>Khoản đã ghi sổ có hiện trên cổng minh bạch không; tự bật khi duyệt, người phụ trách bỏ tick để ẩn.</summary>
    public bool IsPublic { get; set; }
    /// <summary>transfer | invoice | ecommerce | invoice_pdf</summary>
    public List<string> Evidence { get; set; } = new();
    public List<string> EvidenceUrls { get; set; } = new();
    public List<WigoExpenseItem> Items { get; set; } = new();
    /// <summary>Tạm tính (tiền hàng trước giảm giá); null khi không có.</summary>
    public decimal? Subtotal { get; set; }
    /// <summary>Giảm giá / khuyến mãi (dương); null khi không có.</summary>
    public decimal? DiscountAmount { get; set; }
    public string? DiscountNote { get; set; }
    public string? Note { get; set; }
    /// <summary>none | duplicate | budget | category | missing</summary>
    public string Risk { get; set; } = "none";
    public string? TrackingToken { get; set; }
    /// <summary>1w1 đợt E: link ngắn hạn đã dùng để nộp (null = thành viên nộp). Nạp ở GetProjectPageAsync / GetExpenseAsync.</summary>
    public int? SubmitLinkId { get; set; }
    public string? SubmitLinkLabel { get; set; }
    public bool IsGuest => SubmitLinkId != null;
    /// <summary>Tài khoản đã nộp (null với giao dịch nộp ẩn danh qua link cũ).</summary>
    public string? CreatedByUserId { get; set; }
    /// <summary>Lý do (fraud | left | other) khi người nộp đang bị vô hiệu hóa trong dự án này; null = bình thường. Nạp ở GetProjectPageAsync / GetExpenseAsync.</summary>
    public string? SubmitterDisabledReason { get; set; }
    public bool SubmitterDisabled => SubmitterDisabledReason != null;
    /// <summary>Kết quả AI đọc chứng từ + đối chiếu với số liệu người nộp ghi (null = giao dịch cũ hoặc nhập tay không ảnh).</summary>
    public Wigo.Services.Rules.OcrData? Ocr { get; set; }

    // ---- traceability ----
    public bool NoEvidence { get; set; }
    public string? NoEvidenceReason { get; set; }
    /// <summary>Ai nhận tiền.</summary>
    public string Recipient { get; set; } = "—";
    /// <summary>Tên người nhận do người nộp ghi (null = không ghi) và tên chủ tài khoản nhận hoàn tiền; dùng để đối chiếu với người nhận trên ảnh chuyển khoản.</summary>
    public string? RecipientNameRaw { get; set; }
    public string? RefundAccountName { get; set; }
    public string? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    /// <summary>Rule-based warnings (Services/Rules/AnomalyRules), each with its reason.</summary>
    public List<Wigo.Services.Rules.AnomalyFlag> Flags { get; set; } = new();
    /// <summary>"Nhật ký truy vết": submit → review → resubmit…</summary>
    public List<WigoAuditEntry> Trail { get; set; } = new();

    /// <summary>Khoảng ngày hóa đơn: "10/12 – 15/12/2026"; một ngày thì "15/12/2026".</summary>
    public string DateRangeText
    {
        get
        {
            if (DateFrom is not { } from || DateTo is not { } to || from.Date == to.Date) return Date;
            return from.Year == to.Year ? $"{from:dd/MM} – {to:dd/MM/yyyy}" : $"{from:dd/MM/yyyy} – {to:dd/MM/yyyy}";
        }
    }
    public bool HasDateRange => DateFrom is { } f && DateTo is { } t && f.Date != t.Date;

    private IReadOnlyList<WigoInvoice>? _effectiveInvoices;

    /// <summary>
    /// Danh sách hóa đơn mà luật cảnh báo, báo cáo, cổng công khai và chatbot đọc (1w23 đợt 3): hóa đơn trong bảng ExpenseInvoices;
    /// giao dịch chưa có hàng hóa đơn nào (giao dịch cũ chưa chuyển, nhập tay có ghi nơi mua/số HĐ…) thì dựng MỘT hóa đơn tổng hợp từ các cột
    /// cũ (Vendor, InvoiceNumber, Items, Subtotal, DiscountAmount, Ocr) nếu có dữ liệu; không có thì rỗng. Đây là nơi duy nhất dùng cột cũ làm dự phòng.
    /// </summary>
    public IReadOnlyList<WigoInvoice> EffectiveInvoices => _effectiveInvoices ??= BuildEffectiveInvoices();

    private IReadOnlyList<WigoInvoice> BuildEffectiveInvoices()
    {
        if (Invoices.Count > 0) return Invoices;
        static bool Blank(string? s) => string.IsNullOrWhiteSpace(s) || s.Trim() is "—" or "-";
        if (Blank(Vendor) && Blank(InvoiceNumber) && Items.Count == 0 && Subtotal is not > 0 && DiscountAmount is not > 0 && Ocr == null)
            return Array.Empty<WigoInvoice>();
        return new[]
        {
            new WigoInvoice
            {
                Vendor = Blank(Vendor) ? null : Vendor, InvoiceNumber = Blank(InvoiceNumber) ? null : InvoiceNumber, InvoiceDate = TransactionDate,
                Items = Items, Subtotal = Subtotal, Amount = Amount, Ocr = Ocr,
                Adjustments = Wigo.Services.Rules.InvoiceMath.FromLegacyDiscount(DiscountAmount, DiscountNote),
            }
        };
    }

    /// <summary>Ngày của một hóa đơn; hóa đơn chưa có ngày thì lấy ngày giao dịch.</summary>
    public DateTime InvoiceDateOf(WigoInvoice invoice) => (invoice.InvoiceDate ?? TransactionDate).Date;

    /// <summary>Tên người bán của các hóa đơn (không trùng, bỏ trống).</summary>
    public IEnumerable<string> VendorNames => EffectiveInvoices.Select(i => i.Vendor?.Trim()).Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!).Distinct();

    public string Date => TransactionDate.ToString("dd/MM/yyyy");
    public string ShortDate => TransactionDate.ToString("dd/MM");
    public string Time => TransactionDate.ToString("HH:mm");
    public string SubmittedText => SubmittedAt.ToString("dd/MM/yyyy · HH:mm");
    public bool IsUnresolved => Status == ExpenseStatus.Pending || Status == ExpenseStatus.NeedsMore;
    public string TypeLabel => IsIncome ? "khoản thu" : "khoản chi";
}

public class WigoAuditEntry
{
    public string Action { get; set; } = string.Empty;
    public string ActorName { get; set; } = string.Empty;
    public string? ActorRole { get; set; }
    public string? Detail { get; set; }
    public DateTime At { get; set; }
    public int? ExpenseId { get; set; }
    public string AtText => At.ToString("dd/MM/yyyy · HH:mm");

    public string Label => Action switch
    {
        "submitted" => "Nộp giao dịch",
        "resubmitted" => "Bổ sung chứng từ",
        "approved" => "Duyệt & ghi nhận",
        "needs_more" => "Yêu cầu bổ sung",
        "rejected" => "Từ chối",
        "flagged" => "Cảnh báo bất thường",
        "project_created" => "Tạo dự án",
        "project_updated" => "Sửa thông tin dự án",
        "project_archived" => "Đóng sổ & lưu trữ",
        "project_reopened" => "Mở lại dự án",
        "public_on" => "Bật Cổng minh bạch",
        "public_off" => "Tắt Cổng minh bạch",
        "submissions_on" => "Mở nhận chứng từ",
        "submissions_off" => "Dừng nhận chứng từ",
        "category_added" => "Thêm hạng mục ngân sách",
        "funding_added" => "Thêm nguồn tài trợ",
        "access_granted" => "Cấp quyền truy cập",
        "access_changed" => "Đổi quyền truy cập",
        "access_removed" => "Thu hồi quyền truy cập",
        "invite_created" => "Tạo link mời tham gia",
        "invite_revoked" => "Thu hồi link mời",
        "submit_link_created" => "Tạo link nộp cho người ngoài",
        "submit_link_revoked" => "Thu hồi link nộp cho người ngoài",
        "join_requested" => "Yêu cầu tham gia dự án",
        "join_approved" => "Duyệt yêu cầu tham gia",
        "join_rejected" => "Từ chối yêu cầu tham gia",
        "member_disabled" => "Vô hiệu hóa thành viên",
        "member_enabled" => "Mở lại thành viên",
        "report_exported" => "Xuất báo cáo",
        "portal_link_regenerated" => "Tạo link cổng mới",
        "portal_sections" => "Đổi mục hiển thị trên cổng",
        "expense_public" => "Công khai khoản trên cổng",
        "expense_hidden" => "Ẩn khoản khỏi cổng",
        "redacted" => "Che thông tin chứng từ",
        "redaction_not_needed" => "Chứng từ không cần che",
        "redaction_not_public" => "Không công khai file chứng từ",
        "redaction_reset" => "Đặt lại trạng thái che",
        "redaction_ai_suggest" => "Gửi chứng từ cho AI gợi ý vùng che",
        "refund_recorded" => "Ghi nhận hoàn tiền",
        "refund_deleted" => "Xóa lần hoàn tiền",
        "sponsor_sources" => "Gắn nhà tài trợ với nguồn tài trợ",
        "sponsor_benefit_saved" => "Lưu quyền lợi nhà tài trợ",
        "sponsor_benefit_deleted" => "Xóa quyền lợi nhà tài trợ",
        "sponsor_contribution_submitted" => "Nhà tài trợ báo đã chuyển tiền",
        "sponsor_contribution_confirmed" => "Xác nhận khoản góp của nhà tài trợ",
        "sponsor_contribution_rejected" => "Từ chối khoản góp của nhà tài trợ",
        "sponsor_question_asked" => "Nhà tài trợ đặt câu hỏi",
        "sponsor_question_answered" => "Trả lời câu hỏi nhà tài trợ",
        _ => Action,
    };

    public string Icon => Action switch
    {
        "submitted" => "file-up",
        "resubmitted" => "image-plus",
        "approved" => "circle-check",
        "needs_more" => "upload",
        "rejected" => "x",
        "flagged" => "shield-alert",
        "report_exported" => "download",
        "access_granted" or "access_changed" or "access_removed" => "user-cog",
        "invite_created" or "invite_revoked" => "link-2",
        "submit_link_created" => "ticket",
        "submit_link_revoked" => "ticket-x",
        "join_requested" => "user-round-plus",
        "join_approved" or "member_enabled" => "user-check",
        "join_rejected" or "member_disabled" => "user-x",
        "expense_hidden" or "redaction_not_public" => "eye-off",
        "expense_public" => "eye",
        "redacted" or "redaction_not_needed" or "redaction_reset" => "scan-eye",
        "redaction_ai_suggest" => "sparkles",
        "portal_link_regenerated" => "refresh-cw",
        "refund_recorded" => "landmark",
        "refund_deleted" => "trash-2",
        "sponsor_sources" or "sponsor_benefit_saved" or "sponsor_benefit_deleted" or "sponsor_contribution_submitted" or "sponsor_contribution_confirmed" or "sponsor_contribution_rejected" => "heart-handshake",
        "sponsor_question_asked" or "sponsor_question_answered" => "message-circle",
        _ => "history",
    };

    public string Tone => Action switch
    {
        "approved" => "success",
        "needs_more" or "flagged" => "warning",
        "rejected" or "member_disabled" or "join_rejected" => "danger",
        "join_approved" or "member_enabled" => "success",
        "refund_recorded" => "success",
        _ => "neutral",
    };
}

public class WigoMember
{
    public int Id { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? DisplayName { get; set; }
    /// <summary>owner | approver | viewer | submitter | sponsor</summary>
    public string Role { get; set; } = "viewer";
    public string RoleLabel => WigoRoles.Label(Role);
    /// <summary>false = cấp trước theo email, chưa có ai đăng ký bằng email này.</summary>
    public bool HasAccount { get; set; } = true;
    /// <summary>Các vai trò dự án được phép cấp cho tài khoản này (xem <see cref="WigoRoles.AllowedFor"/>).</summary>
    public List<string> AllowedRoles { get; set; } = new();
    /// <summary>Email, hoặc số điện thoại khi tài khoản không có email.</summary>
    public string Contact => !string.IsNullOrWhiteSpace(Email) ? Email! : Phone ?? "—";
    /// <summary>true = dòng cấp trước theo email kiểu cũ (UserId null): không còn hiệu lực từ 1w1 đợt D, chỉ còn nút gỡ.</summary>
    public bool IsLegacy { get; set; }
    public bool IsDisabled { get; set; }
    /// <summary>fraud | left | other</summary>
    public string? DisabledReason { get; set; }
    public string? DisabledNote { get; set; }
    public DateTime? DisabledAt { get; set; }
    public string? DisabledByName { get; set; }
    public string DisabledReasonLabel => WigoMemberStatus.ReasonLabel(DisabledReason);
    /// <summary>Tài khoản của thành viên (để chặn tự vô hiệu hóa chính mình).</summary>
    public string? UserId { get; set; }
}

/// <summary>Lý do vô hiệu hóa thành viên (1w1 đợt D).</summary>
public static class WigoMemberStatus
{
    public const string Fraud = "fraud";
    public const string Left = "left";
    public const string Other = "other";
    public static readonly string[] Reasons = { Fraud, Left, Other };

    public static string ReasonLabel(string? reason) => reason switch
    {
        Fraud => "Nghi gian lận / khai khống",
        Left => "Không còn tham gia",
        Other => "Khác",
        _ => "—",
    };
}

/// <summary>Link mời tham gia dự án, dạng hiển thị trên trang Chia sẻ.</summary>
public class WigoInvite
{
    public int Id { get; set; }
    public string Token { get; set; } = string.Empty;
    public string Role { get; set; } = WigoRoles.Submitter;
    public string? Label { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public int? MaxUses { get; set; }
    public int UseCount { get; set; }
    public DateTime? RevokedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedByName { get; set; }
    /// <summary>active | expired | exhausted | revoked</summary>
    public string State { get; set; } = "active";
    public string StateLabel => State switch { "active" => "Đang hiệu lực", "expired" => "Đã hết hạn", "exhausted" => "Đã hết lượt", _ => "Đã thu hồi" };
    public string ExpiresText => ExpiresAt == null ? "Không hết hạn" : "Hết hạn " + ExpiresAt.Value.ToString("dd/MM/yyyy");
    public string UsesText => MaxUses == null ? $"{UseCount} yêu cầu" : $"{UseCount}/{MaxUses} yêu cầu";
}

/// <summary>Yêu cầu tham gia đang chờ duyệt.</summary>
public class WigoJoinRequest
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string? DisplayName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string RequestedRole { get; set; } = WigoRoles.Submitter;
    public string? Message { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? InviteLabel { get; set; }
    /// <summary>Vai trò dự án được phép cấp cho tài khoản này (theo vai trò hệ thống).</summary>
    public List<string> AllowedRoles { get; set; } = new();
    /// <summary>Vai trò chọn sẵn khi duyệt: vai trò được yêu cầu nếu cho phép, không thì vai trò cao nhất được phép.</summary>
    public string DefaultRole => AllowedRoles.Contains(RequestedRole) ? RequestedRole : AllowedRoles.FirstOrDefault() ?? WigoRoles.Submitter;
    public bool RoleNotAllowed => !AllowedRoles.Contains(RequestedRole);
    public string Contact => !string.IsNullOrWhiteSpace(Email) ? Email! : Phone ?? "—";
    public string CreatedText => CreatedAt.ToString("dd/MM/yyyy · HH:mm");
}

/// <summary>Dự án mà người dùng được nộp chứng từ vào (form nộp giao dịch).</summary>
public record WigoSubmitProject(int Id, string Name);

public static class WigoRoles
{
    public const string Owner = "owner";
    public const string Approver = "approver";
    public const string Viewer = "viewer";
    public const string Submitter = "submitter";
    public const string Sponsor = "sponsor";

    /// <summary>Thứ tự hiển thị / ưu tiên: quyền cao đứng trước.</summary>
    public static readonly string[] All = { Owner, Approver, Viewer, Submitter, Sponsor };

    /// <summary>Vai trò dự án cần quyền quản lý hệ thống (FinanceLead / Admin / SuperAdmin): không bao giờ cấp cho tài khoản chỉ đăng nhập bằng số điện thoại.</summary>
    public static bool IsManagement(string? role) => role is Owner or Approver or Viewer;

    public static string Label(string? role) => role switch
    {
        Owner => "Trưởng dự án",
        Approver => "Người duyệt",
        Viewer => "Người xem",
        Submitter => "Thành viên nộp",
        Sponsor => "Nhà tài trợ",
        "admin" => "Quản trị",
        _ => "—",
    };

    public static string Description(string role) => role switch
    {
        Owner => "Toàn quyền: ngân sách, chia sẻ, phân quyền, duyệt",
        Approver => "Xem và duyệt / yêu cầu bổ sung / từ chối",
        Viewer => "Chỉ xem số liệu, chứng từ và báo cáo",
        Submitter => "Chỉ nộp chứng từ vào dự án; không xem trang quản lý",
        Sponsor => "Chỉ xem báo cáo nhà tài trợ và cổng công khai",
        _ => "",
    };

    /// <summary>Xem trang nội bộ của dự án (tổng quan, hàng chờ, chi tiết giao dịch, thành viên, xuất báo cáo, hỏi đáp sổ).</summary>
    public static bool CanView(string? role) => role is Owner or Approver or Viewer or "admin";
    public static bool CanApprove(string? role) => role is Owner or Approver or "admin";
    public static bool CanManage(string? role) => role is Owner or "admin";
    /// <summary>Nộp chứng từ vào dự án (nhà tài trợ thì không).</summary>
    public static bool CanSubmit(string? role) => role is Owner or Approver or Viewer or Submitter or "admin";
    /// <summary>Mở báo cáo nhà tài trợ: người xem nội bộ hoặc chính nhà tài trợ.</summary>
    public static bool CanSeeSponsorReport(string? role) => CanView(role) || role == Sponsor;

    /// <summary>
    /// Vai trò dự án được phép cấp cho một tài khoản theo vai trò hệ thống của họ:
    /// FinanceLead / Admin / SuperAdmin → cả 5; chỉ Member → nộp hoặc tài trợ; chỉ Sponsor → tài trợ.
    /// </summary>
    public static string[] AllowedFor(IEnumerable<string> systemRoles)
    {
        var set = systemRoles.ToHashSet();
        if (set.Contains(SystemRoles.FinanceLead) || set.Contains(SystemRoles.Admin) || set.Contains(SystemRoles.SuperAdmin)) return All;
        if (set.Contains(SystemRoles.Sponsor) && !set.Contains(SystemRoles.Member)) return new[] { Sponsor };
        return new[] { Submitter, Sponsor };
    }
}

public class WigoNotification
{
    public long Id { get; set; }
    public int ProjectId { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public int? ExpenseId { get; set; }
    public string Title { get; set; } = string.Empty;
    /// <summary>anomaly | submitted | resubmitted | sponsor_* (1w32)</summary>
    public string Kind { get; set; } = "anomaly";
    public List<string> Reasons { get; set; } = new();
    public string? UploaderName { get; set; }
    public DateTime UploadedAt { get; set; }
    public string Severity { get; set; } = "medium";
    public bool IsRead { get; set; }
}

public class WigoOrganizationVm
{
    public List<WigoProject> Projects { get; set; } = new();
    public decimal Received { get; set; }
    public decimal Spent { get; set; }
    public int Pending { get; set; }
    public int Recorded { get; set; }
    public int NeedsMore { get; set; }
    public int FundingSourceCount { get; set; }
    public int ProjectsWithPending { get; set; }
    public int OldestPendingDays { get; set; }
    public int? FirstUnresolvedExpenseId { get; set; }
    public int EvidenceCompletePercent { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class WigoProjectPageVm
{
    public WigoProject Project { get; set; } = new();
    public List<WigoExpense> Expenses { get; set; } = new();
    public DateTime UpdatedAt { get; set; }
    /// <summary>"Lịch sử thao tác" — latest entries for the project.</summary>
    public List<WigoAuditEntry> History { get; set; } = new();
    /// <summary>Current user's role on this project (owner | approver | viewer | admin).</summary>
    public string Role { get; set; } = WigoRoles.Owner;
    public List<WigoMember> Members { get; set; } = new();
    /// <summary>Link mời tham gia (chỉ nạp ở trang Chia sẻ).</summary>
    public List<WigoInvite> Invites { get; set; } = new();
    /// <summary>1w1 đợt E: link nộp ngắn hạn cho người ngoài (chỉ nạp cho người có quyền duyệt ở trang Chia sẻ).</summary>
    public List<WigoSubmitLink> SubmitLinks { get; set; } = new();
    /// <summary>Yêu cầu tham gia đang chờ duyệt (chỉ nạp ở trang Chia sẻ).</summary>
    public List<WigoJoinRequest> JoinRequests { get; set; } = new();
    /// <summary>1w32: thành viên nhà tài trợ → các nguồn tài trợ họ đại diện (chỉ nạp ở trang Chia sẻ).</summary>
    public Dictionary<int, HashSet<int>> SponsorLinks { get; set; } = new();
    /// <summary>Free | Pro | Business</summary>
    public string Plan { get; set; } = "Free";
    public WigoBranding Branding { get; set; } = new();
    /// <summary>Số khoản đã ghi sổ nhưng không công khai (chỉ dùng cho cổng minh bạch).</summary>
    public int HiddenCount { get; set; }
    /// <summary>Tổng chi của các khoản đã ghi sổ nhưng không công khai (chỉ dùng cho cổng minh bạch).</summary>
    public decimal HiddenSpent { get; set; }
    /// <summary>Tổng thu của các khoản đã ghi sổ nhưng không công khai (chỉ dùng cho cổng minh bạch).</summary>
    public decimal HiddenReceived { get; set; }
}

public class WigoBranding
{
    public string Name { get; set; } = "Nhóm Nắng Ấm";
    public string? LogoUrl { get; set; }
    public string? StampUrl { get; set; }
    public string? SignerName { get; set; }
    public string? SignerTitle { get; set; }
    public bool ReportWatermark { get; set; }
}

/// <summary>Báo cáo riêng cho một nhà tài trợ (logo + con dấu + chữ ký).</summary>
public class WigoSponsorReportVm
{
    public WigoProject Project { get; set; } = new();
    public WigoFundingSource Source { get; set; } = new();
    /// <summary>Recorded khoản chi paid from this source.</summary>
    public List<WigoExpense> Expenses { get; set; } = new();
    public WigoBranding Branding { get; set; } = new();
    public bool Watermark { get; set; }
    public string Plan { get; set; } = "Free";
    public DateTime GeneratedAt { get; set; }
    public bool CanEdit { get; set; }
    /// <summary>1w32: người xem là nhà tài trợ (nút quay lại về trang tổng hợp của họ).</summary>
    public bool IsSponsorViewer { get; set; }
}

public class WigoExpensePageVm
{
    public WigoProject Project { get; set; } = new();
    public WigoExpense Expense { get; set; } = new();
    public string Role { get; set; } = WigoRoles.Owner;
    /// <summary>Tình trạng che từng file chứng từ; chỉ nạp cho người có quyền duyệt (rỗng với người khác).</summary>
    public List<Wigo.Services.RedactionFileInfo> Redactions { get; set; } = new();
}

/// <summary>Một ảnh chứng từ đã che để hiển thị trên cổng công khai (1w31 đợt 2).</summary>
public record PublicEvidenceItem(string Url, string Label);

public class WigoMemberBillsVm
{
    public WigoProject Project { get; set; } = new();
    public string MemberName { get; set; } = string.Empty;
    public List<WigoExpense> Expenses { get; set; } = new();
    /// <summary>Giao dịch đang nhập dở (nháp trên server) của thành viên này.</summary>
    public List<Wigo.Services.DraftSummary> Drafts { get; set; } = new();
}

public class WigoPublicOrganizationVm
{
    public string OrganizationName { get; set; } = "Cổng minh bạch WIGO";
    public int Streak { get; set; }
    public string Year { get; set; } = "all";
    public string Source { get; set; } = "all";
    public List<string> Years { get; set; } = new();
    public List<string> Sources { get; set; } = new();
    public List<WigoProject> Projects { get; set; } = new();
    public decimal Received { get; set; }
    public decimal Spent { get; set; }
    public decimal ReceivedFor(WigoProject p) => Source == "all" ? p.Received : p.FundingSources.FirstOrDefault(f => f.Name == Source)?.Amount ?? 0;
    public decimal SpentFor(WigoProject p) => Source == "all" ? p.Spent : p.FundingSources.FirstOrDefault(f => f.Name == Source)?.Spent ?? 0;
}

public class WigoCreateProjectInput
{
    public string Name { get; set; } = string.Empty;
    public decimal Budget { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
}

public class WigoEditProjectInput
{
    /// <summary>Digits only are read ("5.000.000" → 5000000).</summary>
    public string? ApprovalThreshold { get; set; }
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? StartDate { get; set; }
    public string? EndDate { get; set; }
}

public class WigoSubmitInput
{
    public int ProjectId { get; set; }
    public string TransactionType { get; set; } = "chi";
    public string? SubmitterName { get; set; }
    public string? PayerName { get; set; }
    public string? Activity { get; set; }
    public string? Purpose { get; set; }
    public string? Vendor { get; set; }
    public string? TransactionDate { get; set; }
    public string? TransactionTime { get; set; }
    public string? Amount { get; set; }
    public string? InvoiceNumber { get; set; }
    public string? Category { get; set; }
    public string? FundingSource { get; set; }
    public string? ItemsJson { get; set; }
    /// <summary>Tạm tính trước giảm giá (chuỗi như <see cref="Amount"/>); rỗng = không có.</summary>
    public string? Subtotal { get; set; }
    public string? DiscountAmount { get; set; }
    public string? DiscountNote { get; set; }
    /// <summary>1w29: JSON mảng { kind, label, amount, rate?, included? } cho luồng một hóa đơn (không dùng <see cref="InvoicesJson"/>); rỗng + có <see cref="DiscountAmount"/> thì quy đổi thành một dòng giảm giá.</summary>
    public string? AdjustmentsJson { get; set; }
    /// <summary>1w29: lý do khi số tiền nộp khác số tiền AI đọc (luồng một hóa đơn).</summary>
    public string? AmountEditReason { get; set; }
    public List<IFormFile>? TransferFiles { get; set; }
    public List<IFormFile>? InvoiceFiles { get; set; }
    /// <summary>Ai nhận tiền.</summary>
    public string? RecipientName { get; set; }
    /// <summary>"Không có minh chứng" — manual / voice entry without files.</summary>
    public bool NoEvidence { get; set; }
    public string? NoEvidenceReason { get; set; }
    public bool Commitment { get; set; }
    /// <summary>Nháp trên server đang được nộp; ảnh nháp chuyển thành chứng từ rồi nháp bị xóa.</summary>
    public Guid? DraftId { get; set; }
    /// <summary>Các trường AI đã điền mà người nộp sửa lại (amount,date,vendor,invoiceNumber; cách nhau dấu phẩy). Chỉ để hiển thị.</summary>
    public string? OcrEditedFields { get; set; }
    /// <summary>
    /// 1w23: mảng JSON, mỗi phần tử một thẻ hóa đơn { sha256, vendor, taxCode, invoiceSymbol, invoiceNumber, invoiceDate (yyyy-MM-dd), amount, subtotal,
    /// discountAmount, discountNote, items:[{name,quantity,unitPrice}], editedFields:[...] }. Thứ tự mảng là thứ tự hóa đơn; mỗi phần tử khớp đúng một file
    /// hóa đơn theo SHA-256 do server tính. Rỗng khi nhập tay (không có chứng từ) hoặc khi không có hóa đơn (chỉ ảnh chuyển khoản).
    /// </summary>
    public string? InvoicesJson { get; set; }
    /// <summary>"none" = form không còn ảnh nào; null = form cũ (giữ hết ảnh nháp).</summary>
    public string? TransferHashes { get; set; }
    /// <summary>1w25: mảng JSON { sha256, senderName, senderAccount, senderBank, receiverName, receiverAccount, receiverBank } cho từng ảnh chuyển khoản (giá trị AI đọc, người nộp có thể sửa). Rỗng = lấy từ kết quả AI đã lưu đệm.</summary>
    public string? TransfersJson { get; set; }
    /// <summary>1w30: thành viên tự ứng tiền, cần quỹ hoàn lại; bỏ qua với khoản thu.</summary>
    public bool NeedsRefund { get; set; }
    /// <summary>1w30: ngân hàng nhận hoàn tiền (mã BIN VietQR).</summary>
    public string? BankBin { get; set; }
    /// <summary>1w30: số tài khoản nhận hoàn tiền.</summary>
    public string? AccountNumber { get; set; }
    /// <summary>1w30: tên chủ tài khoản (viết hoa không dấu).</summary>
    public string? AccountName { get; set; }
    /// <summary>Ảnh mã QR tài khoản (không bắt buộc); nếu đọc được, thông tin ngân hàng phải khớp mã.</summary>
    public IFormFile? RefundQr { get; set; }
}

/// <summary>Một thẻ hóa đơn trong <see cref="WigoSubmitInput.InvoicesJson"/>.</summary>
public class WigoInvoiceInput
{
    public string? Sha256 { get; set; }
    public string? Vendor { get; set; }
    public string? TaxCode { get; set; }
    public string? InvoiceSymbol { get; set; }
    public string? InvoiceNumber { get; set; }
    public string? InvoiceDate { get; set; }
    public decimal? Amount { get; set; }
    public decimal? Subtotal { get; set; }
    public decimal? DiscountAmount { get; set; }
    public string? DiscountNote { get; set; }
    /// <summary>1w29: các dòng điều chỉnh có dấu; rỗng thì <see cref="DiscountAmount"/>/<see cref="DiscountNote"/> được quy đổi thành một dòng giảm giá.</summary>
    public List<Wigo.Models.InvoiceAdjustment>? Adjustments { get; set; }
    public string? AmountEditReason { get; set; }
    public List<WigoInvoiceItemInput>? Items { get; set; }
    public List<string>? EditedFields { get; set; }
}

/// <summary>Một ảnh chuyển khoản trong <see cref="WigoSubmitInput.TransfersJson"/>.</summary>
public class WigoTransferInput
{
    public string? Sha256 { get; set; }
    public string? SenderName { get; set; }
    public string? SenderAccount { get; set; }
    public string? SenderBank { get; set; }
    public string? ReceiverName { get; set; }
    public string? ReceiverAccount { get; set; }
    public string? ReceiverBank { get; set; }
}

public class WigoInvoiceItemInput
{
    public string? Name { get; set; }
    public decimal? Quantity { get; set; }
    public decimal? UnitPrice { get; set; }
    /// <summary>1w29: giảm giá riêng của món (số dương).</summary>
    public List<Wigo.Models.InvoiceItemDiscount>? Discounts { get; set; }
    public decimal? VatRate { get; set; }
    public decimal? LineTotal { get; set; }
}

/// <summary>Trang /Join/{token} (1w1 đợt D).</summary>
public class WigoJoinPageVm
{
    public string Token { get; set; } = string.Empty;
    /// <summary>
    /// invalid (link sai / thu hồi) | expired | exhausted | blocked (bị vô hiệu hóa trong dự án) | member | pending | login (chưa đăng nhập) | ready (gửi được yêu cầu).
    /// </summary>
    public string State { get; set; } = "invalid";
    /// <summary>Chỉ có khi link còn hiệu lực hoặc người xem đã là thành viên.</summary>
    public int? ProjectId { get; set; }
    public string? ProjectName { get; set; }
    public string Role { get; set; } = WigoRoles.Submitter;
    public string RoleLabel => WigoRoles.Label(Role);
    /// <summary>Vai trò hiện tại khi State = member.</summary>
    public string? MemberRole { get; set; }
    /// <summary>Link vào dự án (nộp chứng từ cho thành viên nộp, trang dự án cho người xem trở lên).</summary>
    public bool MemberCanViewProject => WigoRoles.CanView(MemberRole);
    /// <summary>Đúng cho vai trò quản lý (owner / approver / viewer): đăng nhập bằng email + mật khẩu. Ngược lại dùng đăng nhập thành viên.</summary>
    public bool ManagementRole => WigoRoles.IsManagement(Role);
}

/// <summary>Hàng chờ che chứng từ (1w31).</summary>
public class WigoRedactionQueueVm
{
    public WigoProject Project { get; set; } = null!;
    public string Role { get; set; } = "";
    public string Filter { get; set; } = "pending";
    public List<Wigo.Services.RedactionRow> Rows { get; set; } = new();
    public Dictionary<RedactionStatus, int> Counts { get; set; } = new();
}

/// <summary>Trình soạn che thông tin một file chứng từ (1w31).</summary>
public class WigoRedactionEditVm
{
    public WigoProject Project { get; set; } = null!;
    public Wigo.Services.RedactionRow Row { get; set; } = null!;
    public string OriginalUrl { get; set; } = "";
    public List<string> RedactedImageUrls { get; set; } = new();
    public int? NextId { get; set; }
    public int PendingLeft { get; set; }
    public bool AiAvailable { get; set; }
    public string? AiModelName { get; set; }
    public string SuggestUrl { get; set; } = "";
}
