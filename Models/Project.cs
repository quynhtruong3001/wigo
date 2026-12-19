namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Wigo.Models.Enums;

public class Project
{
    [Key]
    public int Id { get; set; }

    [Required]
    [StringLength(200)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal Budget { get; set; }

    [Required]
    public ProjectStatus Status { get; set; }

    [Required]
    public DateTime CreatedDate { get; set; }

    [ForeignKey("CreatedByUserId")]
    public string? CreatedByUserId { get; set; }

    public virtual User? CreatedByUser { get; set; }

    public virtual ICollection<Expense> Expenses { get; set; } = new List<Expense>();
    public bool IsArchived { get; set; } = false;

    // ---- WIGO UI fields (see tranbaoanh lib/demo-types.ts → Project) ----

    [StringLength(200)]
    public string Organization { get; set; } = "Nhóm Nắng Ấm";

    public DateTime? StartDate { get; set; }

    public DateTime? EndDate { get; set; }

    /// <summary>Cổng minh bạch công khai đang bật; mặc định tắt.</summary>
    public bool PublicEnabled { get; set; } = false;

    /// <summary>Dự án được liệt kê (kèm link cổng) trên trang công khai tổng hợp /org; chỉ có tác dụng khi PublicEnabled. Mặc định tắt.</summary>
    public bool ListedOnOrgPage { get; set; } = false;

    /// <summary>Mã ngẫu nhiên của link cổng /p/{token}; tạo lại thì link cũ ngừng.</summary>
    [StringLength(32)]
    public string? PublicToken { get; set; }

    /// <summary>Các phần của cổng bị ẩn, cách nhau bởi dấu phẩy; null = hiện tất cả.</summary>
    [StringLength(200)]
    public string? PortalHiddenSections { get; set; }

    /// <summary>Link nộp chứng từ đang nhận giao dịch mới.</summary>
    public bool SubmissionsOpen { get; set; } = true;

    [StringLength(200)]
    public string? Location { get; set; }

    /// <summary>Report line "3. Tác động do ban tổ chức nhập".</summary>
    [StringLength(500)]
    public string? ImpactNote { get; set; }

    /// <summary>Public "Kết quả hoạt động" tiles, format: icon|value|label;icon|value|label</summary>
    [StringLength(500)]
    public string? ImpactItems { get; set; }

    public virtual ICollection<BudgetCategory> Categories { get; set; } = new List<BudgetCategory>();

    public virtual ICollection<FundingSource> FundingSources { get; set; } = new List<FundingSource>();
    public DateTime? ArchivedAt { get; set; }

    /// <summary>Khoản từ ngưỡng này trở lên cần người có quyền duyệt xác nhận; dùng cho luật "nhiều khoản sát ngưỡng duyệt".</summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal ApprovalThreshold { get; set; } = 5_000_000;

    public virtual ICollection<ProjectMember> Members { get; set; } = new List<ProjectMember>();
}