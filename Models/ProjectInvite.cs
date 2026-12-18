namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// Link mời tham gia dự án (1w1 đợt D): /Join/{Token}. Người mở link đăng nhập rồi gửi yêu cầu; Trưởng dự án duyệt mới thành thành viên.
/// Một dự án có nhiều link; mỗi link mời một vai trò, có thể hết hạn / giới hạn số yêu cầu / thu hồi.
/// </summary>
public class ProjectInvite
{
    [Key]
    public int Id { get; set; }

    public int ProjectId { get; set; }
    public virtual Project Project { get; set; } = null!;

    /// <summary>Chuỗi ngẫu nhiên an toàn cho URL (RandomNumberGenerator), duy nhất.</summary>
    [Required, StringLength(64)]
    public string Token { get; set; } = string.Empty;

    /// <summary>owner | approver | viewer | submitter | sponsor: vai trò link này mời (Trưởng dự án vẫn chọn lại khi duyệt).</summary>
    [Required, StringLength(20)]
    public string Role { get; set; } = "submitter";

    [StringLength(100)]
    public string? Label { get; set; }

    /// <summary>UTC; null = không hết hạn.</summary>
    public DateTime? ExpiresAt { get; set; }

    /// <summary>Số yêu cầu tối đa được tạo qua link này; null = không giới hạn.</summary>
    public int? MaxUses { get; set; }

    /// <summary>Số yêu cầu đã tạo qua link này.</summary>
    public int UseCount { get; set; }

    public DateTime? RevokedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    [StringLength(150)]
    public string? CreatedByName { get; set; }

    /// <summary>revoked | expired | exhausted | active</summary>
    public string StateAt(DateTime utcNow) =>
        RevokedAt != null ? "revoked"
        : ExpiresAt != null && ExpiresAt <= utcNow ? "expired"
        : MaxUses != null && UseCount >= MaxUses ? "exhausted"
        : "active";
}
