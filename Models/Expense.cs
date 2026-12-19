namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Wigo.Models.Enums;

public class Expense
{
    [Key]
    public int Id { get; set; }

    [Required]
    public int ProjectId { get; set; }

    [ForeignKey("ProjectId")]
    public virtual Project Project { get; set; } = null!;

    [Column(TypeName = "decimal(18,2)")]
    public decimal Amount { get; set; }

    [Column(TypeName = "nchar(3)")]
    public string Currency { get; set; } = "VNĐ";

    [StringLength(500)]
    public string? Description { get; set; }

    [StringLength(200)]
    public string? ReceiptUrl { get; set; }
    [StringLength(100)]
    public string? DocumentType { get; set; } = "Hóa đơn / biên nhận";

    /// <summary>Tạm tính / tiền hàng trước giảm giá (giá trị dương). Null = hóa đơn không có hoặc giao dịch cũ.</summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal? Subtotal { get; set; }

    /// <summary>Số tiền giảm giá / khuyến mãi (giá trị dương). <see cref="Amount"/> là số cuối cùng đã trả sau giảm.</summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal? DiscountAmount { get; set; }

    [StringLength(200)]
    public string? DiscountNote { get; set; }

    [Column(TypeName = "nvarchar(MAX)")]
    public string? OcrData { get; set; }

    [Required]
    public ExpenseStatus Status { get; set; }

    [Required]
    public DateTime CreatedDate { get; set; }

    [ForeignKey("CreatedByUserId")]
    public string? CreatedByUserId { get; set; }

    public virtual User? CreatedByUser { get; set; }

    // ---- WIGO UI fields (see tranbaoanh lib/demo-types.ts → Expense) ----

    [StringLength(100)]
    public string? SubmitterName { get; set; }

    [StringLength(100)]
    public string? PayerName { get; set; }

    /// <summary>Đơn vị bán hàng / nguồn thu.</summary>
    [StringLength(200)]
    public string? Vendor { get; set; }

    [StringLength(100)]
    public string? InvoiceNumber { get; set; }

    /// <summary>Budget category name (BudgetCategory.Name) or income source label.</summary>
    [StringLength(100)]
    public string? Category { get; set; }

    [StringLength(150)]
    public string? FundingSourceName { get; set; }

    [StringLength(200)]
    public string? Activity { get; set; }

    /// <summary>Date/time printed on the receipt (CreatedDate is when it was submitted).</summary>
    public DateTime? TransactionDate { get; set; }

    /// <summary>Ngày hóa đơn sớm nhất của giao dịch (giờ địa phương). Ngày chuyển khoản không tính.</summary>
    public DateTime? DateFrom { get; set; }

    /// <summary>Ngày hóa đơn muộn nhất ("ngày cuối"), dùng để sắp xếp và lọc. Ngày chuyển khoản không tính.</summary>
    public DateTime? DateTo { get; set; }

    /// <summary>Các hóa đơn của giao dịch. Các cột hóa đơn cũ trên Expense vẫn được ghi song song đến batch 3.</summary>
    public virtual ICollection<ExpenseInvoice> Invoices { get; set; } = new List<ExpenseInvoice>();

    /// <summary>Các ảnh chuyển khoản của giao dịch.</summary>
    public virtual ICollection<ExpenseTransfer> Transfers { get; set; } = new List<ExpenseTransfer>();

    /// <summary>Comma separated: transfer,invoice,ecommerce,invoice_pdf</summary>
    [StringLength(100)]
    public string? EvidenceKinds { get; set; }

    /// <summary>All uploaded files, separated by '|'. ReceiptUrl keeps the first one.</summary>
    [Column(TypeName = "nvarchar(MAX)")]
    public string? EvidenceUrls { get; set; }

    /// <summary>JSON array of { name, quantity, unitPrice }.</summary>
    [Column(TypeName = "nvarchar(MAX)")]
    public string? ItemsJson { get; set; }

    /// <summary>Note from the finance lead shown to the submitter.</summary>
    [StringLength(500)]
    public string? ReviewNote { get; set; }

    /// <summary>none | duplicate | budget | category | missing</summary>
    [StringLength(20)]
    public string? Risk { get; set; }

    // ---- Traceability ("Nhật ký truy vết") ----

    /// <summary>Submitted through "Không có minh chứng" (manual / voice entry).</summary>
    public bool NoEvidence { get; set; }

    [StringLength(500)]
    public string? NoEvidenceReason { get; set; }

    /// <summary>Ai nhận tiền: the payee of a khoản chi, or the person who received a khoản thu.</summary>
    [StringLength(150)]
    public string? RecipientName { get; set; }

    [StringLength(150)]
    public string? ReviewedByName { get; set; }

    [StringLength(450)]
    public string? ReviewedByUserId { get; set; }

    /// <summary>UTC.</summary>
    public DateTime? ReviewedAt { get; set; }

    [StringLength(45)]
    public string? SubmitterIp { get; set; }

    // ---- 1w1 đợt E: nộp qua link ngắn hạn của người ngoài (CreatedByUserId = null) ----

    /// <summary>Link ngắn hạn đã dùng để nộp; null = nộp bởi thành viên có tài khoản.</summary>
    public int? SubmitLinkId { get; set; }

    /// <summary>Số điện thoại người ngoài đã chuẩn hóa (0xxxxxxxxx). Dữ liệu cá nhân: không đưa vào cổng công khai, báo cáo, URL, nhật ký.</summary>
    [StringLength(15)]
    public string? SubmitterPhone { get; set; }

    /// <summary>Mã BIN VietQR của ngân hàng nhận hoàn tiền (6 chữ số).</summary>
    [StringLength(10)]
    public string? RefundBankBin { get; set; }

    [StringLength(100)]
    public string? RefundBankName { get; set; }

    /// <summary>Số tài khoản nhận hoàn tiền (dữ liệu cá nhân: đầy đủ chỉ ở trang duyệt của người có quyền duyệt, nơi khác che 4 số cuối).</summary>
    [StringLength(25)]
    public string? RefundAccountNumber { get; set; }

    [StringLength(100)]
    public string? RefundAccountName { get; set; }

    /// <summary>Khoản đã ghi sổ có hiện trên cổng minh bạch không; tự bật khi duyệt, người phụ trách bỏ tick để ẩn.</summary>
    public bool IsPublic { get; set; }

    /// <summary>Bản che chứng từ của giao dịch trước khi lên cổng minh bạch.</summary>
    public virtual ICollection<EvidenceRedaction> Redactions { get; set; } = new List<EvidenceRedaction>();

    /// <summary>Ảnh mã QR tài khoản người ngoài tải lên (/uploads/refund-qr/...); chỉ phục vụ qua action kiểm quyền.</summary>
    [StringLength(200)]
    public string? RefundQrUrl { get; set; }

    // ---- 1w30: hoàn tiền cho người ứng trước ----

    /// <summary>true = người nộp tự ứng tiền, quỹ phải hoàn lại (luôn true với giao dịch nộp qua link người ngoài). false = chi thẳng bằng tiền quỹ.</summary>
    public bool NeedsRefund { get; set; }

    /// <summary>Các lần hoàn tiền đã ghi nhận; có thể hoàn nhiều lần cho tới khi đủ số đã duyệt (<see cref="Amount"/>).</summary>
    public virtual ICollection<ExpenseRefund> Refunds { get; set; } = new List<ExpenseRefund>();
}
