namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

/// <summary>Một lần hoàn tiền của giao dịch (<see cref="Expense"/>); một giao dịch có thể được hoàn nhiều lần cho tới khi đủ số tiền đã duyệt.</summary>
public class ExpenseRefund
{
    [Key]
    public int Id { get; set; }

    public int ExpenseId { get; set; }

    [ForeignKey("ExpenseId")]
    public virtual Expense Expense { get; set; } = null!;

    /// <summary>Số tiền của lần hoàn này (dương).</summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal Amount { get; set; }

    /// <summary>Ngày chuyển khoản, giờ địa phương, chỉ phần ngày (giống <see cref="Expense.TransactionDate"/>).</summary>
    public DateTime PaidOn { get; set; }

    /// <summary>Ảnh/PDF chuyển khoản dạng /uploads/refunds/&lt;guid&gt;.&lt;ext&gt;; chỉ phục vụ qua action kiểm quyền.</summary>
    [Required]
    [StringLength(200)]
    public string ProofUrl { get; set; } = string.Empty;

    [StringLength(300)]
    public string? Note { get; set; }

    [StringLength(450)]
    public string? CreatedByUserId { get; set; }

    [StringLength(150)]
    public string CreatedByName { get; set; } = string.Empty;

    /// <summary>UTC.</summary>
    public DateTime CreatedAt { get; set; }
}
