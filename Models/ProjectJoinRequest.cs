namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// Yêu cầu tham gia dự án (1w1 đợt D). Tạo từ link mời (InviteId) hoặc, ở đợt E, từ link nộp chứng từ dài hạn (InviteId = null, role submitter).
/// Mỗi yêu cầu chờ Trưởng dự án duyệt; một người chỉ có tối đa một yêu cầu đang chờ cho mỗi dự án.
/// </summary>
public class ProjectJoinRequest
{
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Rejected = "rejected";

    [Key]
    public int Id { get; set; }

    public int ProjectId { get; set; }
    public virtual Project Project { get; set; } = null!;

    [Required]
    public string UserId { get; set; } = string.Empty;
    public virtual User User { get; set; } = null!;

    /// <summary>Link mời đã dùng; null khi tạo không qua link mời (đợt E).</summary>
    public int? InviteId { get; set; }
    public virtual ProjectInvite? Invite { get; set; }

    [Required, StringLength(20)]
    public string RequestedRole { get; set; } = "submitter";

    [StringLength(300)]
    public string? Message { get; set; }

    /// <summary>pending | approved | rejected</summary>
    [Required, StringLength(10)]
    public string Status { get; set; } = Pending;

    [StringLength(300)]
    public string? DecisionNote { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? DecidedAt { get; set; }

    [StringLength(150)]
    public string? DecidedByName { get; set; }
}
