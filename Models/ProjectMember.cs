namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// "Phân quyền truy cập" — per-project access, available on Free and Pro as well as Business.
/// Mỗi dự án luôn có ít nhất một Trưởng dự án (owner); không còn quy tắc "dự án chưa có thành viên thì mọi FinanceLead là owner" (từ 1w1).
/// </summary>
public class ProjectMember
{
    [Key]
    public int Id { get; set; }

    public int ProjectId { get; set; }

    public virtual Project Project { get; set; } = null!;

    [Required, StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [StringLength(150)]
    public string? DisplayName { get; set; }

    /// <summary>owner | approver | viewer</summary>
    [Required, StringLength(20)]
    public string Role { get; set; } = "viewer";

    public DateTime CreatedAt { get; set; }

    [StringLength(150)]
    public string? AddedBy { get; set; }
}
