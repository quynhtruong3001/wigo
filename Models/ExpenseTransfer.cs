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

    /// <summary>Người chuyển / người nhận in trên ảnh chuyển khoản (AI đọc, người nộp sửa được); null = không đọc được.</summary>
    [StringLength(200)] public string? SenderName { get; set; }
    [StringLength(50)] public string? SenderAccount { get; set; }
    [StringLength(100)] public string? SenderBank { get; set; }
    [StringLength(200)] public string? ReceiverName { get; set; }
    [StringLength(50)] public string? ReceiverAccount { get; set; }
    [StringLength(100)] public string? ReceiverBank { get; set; }

    /// <summary>Phân loại "có phải chứng từ" của file (1w33): receipt | bank_transfer | other; null nếu chưa kiểm.</summary>
    [MaxLength(20)] public string? DocKind { get; set; }
    public double? DocOther { get; set; }
    public double? DocEvidence { get; set; }
    public bool? DocSuspicious { get; set; }
}
