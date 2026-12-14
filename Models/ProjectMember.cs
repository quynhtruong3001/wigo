namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// "Phân quyền truy cập" — per-project access, available on Free and Pro as well as Business.
/// A project without any member rows stays open to every finance lead (behaviour before access control).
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
