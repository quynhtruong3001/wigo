namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// "Phân quyền truy cập" — per-project access, available on Free and Pro as well as Business.
/// Mỗi dự án luôn có ít nhất một Trưởng dự án (owner); không còn quy tắc "dự án chưa có thành viên thì mọi FinanceLead là owner" (từ 1w1).
/// Từ 1w1 đợt C quyền vào dự án chỉ đến từ dòng này (khớp UserId; đợt D bỏ khớp theo Email); 5 vai trò: owner, approver, viewer, submitter, sponsor.
/// </summary>
public class ProjectMember
{
    [Key]
    public int Id { get; set; }

    public int ProjectId { get; set; }

    public virtual Project Project { get; set; } = null!;

    /// <summary>Tài khoản đã gắn với dòng này (khớp theo số điện thoại hoặc email khi cấp quyền). Null = cấp trước theo email, chưa có tài khoản.</summary>
    public string? UserId { get; set; }

    public virtual User? User { get; set; }

    /// <summary>Email viết thường. Null khi tài khoản chỉ có số điện thoại.</summary>
    [StringLength(256)]
    public string? Email { get; set; }

    [StringLength(150)]
    public string? DisplayName { get; set; }

    /// <summary>owner | approver | viewer | submitter | sponsor</summary>
    [Required, StringLength(20)]
    public string Role { get; set; } = "viewer";

    public DateTime CreatedAt { get; set; }

    [StringLength(150)]
    public string? AddedBy { get; set; }

    public const string StatusActive = "active";
    public const string StatusDisabled = "disabled";

    /// <summary>active | disabled. Vô hiệu hóa (1w1 đợt D): dòng còn đó nhưng không có vai trò nào trong dự án và không gửi lại yêu cầu tham gia được.</summary>
    [Required, StringLength(10)]
    public string Status { get; set; } = StatusActive;

    /// <summary>fraud | left | other (chỉ có khi Status = disabled).</summary>
    [StringLength(10)]
    public string? DisabledReason { get; set; }

    [StringLength(500)]
    public string? DisabledNote { get; set; }

    /// <summary>UTC.</summary>
    public DateTime? DisabledAt { get; set; }

    [StringLength(150)]
    public string? DisabledByName { get; set; }

    public bool IsDisabled => Status == StatusDisabled;
}
