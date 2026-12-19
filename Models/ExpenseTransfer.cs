namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

/// <summary>Một ảnh chuyển khoản thuộc một giao dịch (<see cref="Expense"/>).</summary>
public class ExpenseTransfer
{
    [Key]
    public int Id { get; set; }

    public int ExpenseId { get; set; }

    [ForeignKey("ExpenseId")]
    public virtual Expense Expense { get; set; } = null!;

    public int SortOrder { get; set; }

    [Required]
    [StringLength(200)]
    public string FileUrl { get; set; } = "";

    [StringLength(64)]
    public string? FileSha256 { get; set; }

    [StringLength(260)]
    public string? FileName { get; set; }

    /// <summary>Số tiền đọc từ OCR (cache); null nếu chưa đọc được.</summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal? Amount { get; set; }

    /// <summary>Ngày chuyển khoản đọc từ OCR, giờ địa phương.</summary>
    public DateTime? TransferDate { get; set; }

    [StringLength(100)]
    public string? OcrModelKey { get; set; }

    /// <summary>Phân loại "có phải chứng từ" của file (1w33): receipt | bank_transfer | other; null nếu chưa kiểm.</summary>
    [MaxLength(20)] public string? DocKind { get; set; }
    public double? DocOther { get; set; }
    public double? DocEvidence { get; set; }
    public bool? DocSuspicious { get; set; }
}
