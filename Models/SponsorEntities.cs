namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

/// <summary>
/// 1w32: nhà tài trợ (thành viên dự án vai trò sponsor) đại diện cho một hoặc nhiều nguồn tài trợ của CÙNG dự án; một nguồn có thể có nhiều nhà tài trợ.
/// Xóa thành viên thì xóa theo các liên kết; liên kết → nguồn dùng NoAction (SQL Server không cho hai đường cascade từ Project), nên mọi chỗ xóa nguồn phải xóa liên kết trước.
/// </summary>
public class SponsorSourceLink
{
    [Key]
    public int Id { get; set; }

    public int ProjectMemberId { get; set; }

    [ForeignKey("ProjectMemberId")]
    public virtual ProjectMember Member { get; set; } = null!;

    public int FundingSourceId { get; set; }

    [ForeignKey("FundingSourceId")]
    public virtual FundingSource Source { get; set; } = null!;

    public DateTime CreatedAt { get; set; }
}

/// <summary>Quyền lợi truyền thông của một nguồn tài trợ (banner, nhắc tên…), có minh chứng ảnh/PDF/link.</summary>
public class SponsorBenefit
{
    public const string Planned = "planned";
    public const string Done = "done";
    public const int MaxProofs = 10;

    [Key]
    public int Id { get; set; }

    public int ProjectId { get; set; }

    [ForeignKey("ProjectId")]
    public virtual Project Project { get; set; } = null!;

    public int FundingSourceId { get; set; }

    [ForeignKey("FundingSourceId")]
    public virtual FundingSource Source { get; set; } = null!;

    [Required, StringLength(200)]
    public string Title { get; set; } = string.Empty;

    [StringLength(2000)]
    public string? Description { get; set; }

    public DateTime? DueDate { get; set; }

    /// <summary>planned | done</summary>
    [Required, StringLength(10)]
    public string Status { get; set; } = Planned;

    /// <summary>Các file minh chứng (/uploads/sponsor-benefits/…), cách nhau bởi '|'.</summary>
    [StringLength(4000)]
    public string? ProofUrls { get; set; }

    [StringLength(500)]
    public string? ProofLink { get; set; }

    /// <summary>Hiện trên cổng minh bạch khi mục "benefits" của cổng đang bật.</summary>
    public bool IsPublic { get; set; }

    [StringLength(150)]
    public string? CreatedByName { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    [NotMapped]
    public List<string> ProofUrlList =>
        string.IsNullOrEmpty(ProofUrls) ? new() : ProofUrls.Split('|', StringSplitOptions.RemoveEmptyEntries).ToList();
}

/// <summary>Nhà tài trợ báo đã chuyển tiền; người duyệt xác nhận thì cộng vào <see cref="FundingSource.Amount"/> (không tạo khoản thu).</summary>
public class SponsorContribution
{
    public const string Pending = "pending";
    public const string Confirmed = "confirmed";
    public const string Rejected = "rejected";

    [Key]
    public int Id { get; set; }

    public int ProjectId { get; set; }

    [ForeignKey("ProjectId")]
    public virtual Project Project { get; set; } = null!;

    public int FundingSourceId { get; set; }

    [ForeignKey("FundingSourceId")]
    public virtual FundingSource Source { get; set; } = null!;

    [Required, StringLength(450)]
    public string SubmittedByUserId { get; set; } = string.Empty;

    [StringLength(150)]
    public string? SubmittedByName { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal Amount { get; set; }

    public DateTime TransferDate { get; set; }

    [StringLength(4000)]
    public string? ProofUrls { get; set; }

    [StringLength(1000)]
    public string? Note { get; set; }

    /// <summary>pending | confirmed | rejected</summary>
    [Required, StringLength(10)]
    public string Status { get; set; } = Pending;

    [StringLength(450)]
    public string? ReviewedByUserId { get; set; }

    [StringLength(150)]
    public string? ReviewedByName { get; set; }

    public DateTime? ReviewedAt { get; set; }

    [StringLength(500)]
    public string? RejectReason { get; set; }

    public DateTime CreatedAt { get; set; }

    [NotMapped]
    public List<string> ProofUrlList =>
        string.IsNullOrEmpty(ProofUrls) ? new() : ProofUrls.Split('|', StringSplitOptions.RemoveEmptyEntries).ToList();
}

/// <summary>Câu hỏi của nhà tài trợ về một khoản đã ghi sổ; người duyệt trả lời trên trang quản lý.</summary>
public class SponsorQuestion
{
    [Key]
    public int Id { get; set; }

    public int ProjectId { get; set; }

    [ForeignKey("ProjectId")]
    public virtual Project Project { get; set; } = null!;

    public int ExpenseId { get; set; }

    [ForeignKey("ExpenseId")]
    public virtual Expense Expense { get; set; } = null!;

    [Required, StringLength(450)]
    public string AskerUserId { get; set; } = string.Empty;

    [StringLength(150)]
    public string? AskerName { get; set; }

    [Required, StringLength(1000)]
    public string Question { get; set; } = string.Empty;

    [StringLength(2000)]
    public string? Answer { get; set; }

    [StringLength(450)]
    public string? AnsweredByUserId { get; set; }

    [StringLength(150)]
    public string? AnsweredByName { get; set; }

    public DateTime AskedAt { get; set; }

    public DateTime? AnsweredAt { get; set; }
}
