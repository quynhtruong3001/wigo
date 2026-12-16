namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

/// <summary>Một hóa đơn thuộc một giao dịch (<see cref="Expense"/>). Mỗi hóa đơn có đúng một tệp, hoặc không có tệp (dòng chuyển từ dữ liệu cũ).</summary>
public class ExpenseInvoice
{
    [Key]
    public int Id { get; set; }

    public int ExpenseId { get; set; }

    [ForeignKey("ExpenseId")]
    public virtual Expense Expense { get; set; } = null!;

    /// <summary>Thứ tự hiển thị trong giao dịch (từ 0).</summary>
    public int SortOrder { get; set; }

    /// <summary>Đường dẫn tệp dạng /uploads/receipts/...; null với dòng chuyển từ dữ liệu cũ (tệp cũ nằm ở <see cref="Expense.EvidenceUrls"/>).</summary>
    [StringLength(200)]
    public string? FileUrl { get; set; }

    [StringLength(64)]
    public string? FileSha256 { get; set; }

    /// <summary>Tên tệp gốc người dùng tải lên.</summary>
    [StringLength(260)]
    public string? FileName { get; set; }

    [StringLength(200)]
    public string? Vendor { get; set; }

    /// <summary>Mã số thuế bên bán.</summary>
    [StringLength(20)]
    public string? TaxCode { get; set; }

    /// <summary>Ký hiệu hóa đơn.</summary>
    [StringLength(20)]
    public string? InvoiceSymbol { get; set; }

    [StringLength(100)]
    public string? InvoiceNumber { get; set; }

    /// <summary>Ngày trên hóa đơn, giờ địa phương (giống <see cref="Expense.TransactionDate"/>).</summary>
    public DateTime? InvoiceDate { get; set; }

    /// <summary>JSON mảng { name, quantity, unitPrice }, cùng dạng với <see cref="Expense.ItemsJson"/>.</summary>
    [Column(TypeName = "nvarchar(MAX)")]
    public string? ItemsJson { get; set; }

    /// <summary>Tạm tính trước giảm giá (dương).</summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal? Subtotal { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal? DiscountAmount { get; set; }

    [StringLength(200)]
    public string? DiscountNote { get; set; }

    /// <summary>Tổng tiền đã trả của hóa đơn này (dương).</summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal Amount { get; set; }

    /// <summary>JSON đối chiếu OCR (<c>OcrComparison</c>), chỉ dựng từ tệp của hóa đơn này.</summary>
    [Column(TypeName = "nvarchar(MAX)")]
    public string? OcrData { get; set; }
}
