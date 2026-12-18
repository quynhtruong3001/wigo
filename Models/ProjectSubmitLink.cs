namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

/// <summary>
/// Link nộp chứng từ NGẮN HẠN cho người ngoài (1w1 đợt E): /g/{Token}. Người mở link không cần tài khoản, tự ghi tên, số điện thoại và
/// tài khoản nhận hoàn tiền. Một dự án có nhiều link; mỗi link bắt buộc có nhãn và hạn dùng (tối đa 30 ngày), tùy chọn giới hạn tổng số lần nộp,
/// số lần nộp mỗi số điện thoại, số tiền mỗi giao dịch và tập hạng mục được chọn. Thu hồi được bất kỳ lúc nào.
/// </summary>
public class ProjectSubmitLink
{
    public const int MaxDays = 30;

    [Key]
    public int Id { get; set; }

    public int ProjectId { get; set; }
    public virtual Project Project { get; set; } = null!;

    /// <summary>Chuỗi ngẫu nhiên an toàn cho URL (RandomNumberGenerator), duy nhất.</summary>
    [Required, StringLength(64)]
    public string Token { get; set; } = string.Empty;

    [Required, StringLength(100)]
    public string Label { get; set; } = string.Empty;

    /// <summary>UTC. Bắt buộc, tối đa <see cref="MaxDays"/> ngày kể từ lúc tạo.</summary>
    public DateTime ExpiresAt { get; set; }

    /// <summary>Tổng số lần nộp tối đa; null = không giới hạn.</summary>
    public int? MaxSubmissions { get; set; }

    /// <summary>Số lần nộp tối đa của mỗi số điện thoại; null = không giới hạn.</summary>
    public int? MaxPerPhone { get; set; }

    /// <summary>Số tiền tối đa mỗi giao dịch (VNĐ); null = không giới hạn.</summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal? MaxAmount { get; set; }

    /// <summary>JSON mảng Id hạng mục (BudgetCategory) được chọn; null = mọi hạng mục.</summary>
    [Column(TypeName = "nvarchar(MAX)")]
    public string? AllowedCategoryIdsJson { get; set; }

    /// <summary>Số lần đã nộp qua link này (tăng nguyên tử bằng ExecuteUpdate có điều kiện).</summary>
    public int UseCount { get; set; }

    public DateTime? RevokedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    [StringLength(150)]
    public string? CreatedByName { get; set; }

    /// <summary>revoked | expired | exhausted | active</summary>
    public string StateAt(DateTime utcNow) =>
        RevokedAt != null ? "revoked"
        : ExpiresAt <= utcNow ? "expired"
        : MaxSubmissions != null && UseCount >= MaxSubmissions ? "exhausted"
        : "active";
}
