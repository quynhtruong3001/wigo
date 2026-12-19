namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Wigo.Models.Enums;

/// <summary>
/// Bản che của một file chứng từ trước khi công khai trên cổng minh bạch.
/// Cổng chỉ hiển thị ảnh đã xuất lại trong <see cref="RedactedUrls"/>, không bao giờ dùng file gốc.
/// </summary>
public class EvidenceRedaction
{
    [Key]
    public int Id { get; set; }

    public int ExpenseId { get; set; }

    [ForeignKey("ExpenseId")]
    public virtual Expense? Expense { get; set; }

    /// <summary>Một phần tử trong <see cref="Expense.EvidenceUrls"/>.</summary>
    [Required, StringLength(500)]
    public string SourceUrl { get; set; } = string.Empty;

    /// <summary>Trạng thái che; mặc định chờ che.</summary>
    public RedactionStatus Status { get; set; } = RedactionStatus.Pending;

    /// <summary>Các ảnh đã che, cách nhau bởi '|' (mỗi trang một ảnh; PDF nguồn thành nhiều trang).</summary>
    [StringLength(4000)]
    public string? RedactedUrls { get; set; }

    /// <summary>Số ảnh đã che.</summary>
    public int PageCount { get; set; }

    [StringLength(450)]
    public string? UpdatedByUserId { get; set; }

    [StringLength(200)]
    public string? UpdatedByName { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    [NotMapped]
    public IReadOnlyList<string> RedactedUrlList =>
        string.IsNullOrEmpty(RedactedUrls) ? [] : RedactedUrls.Split('|', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Ảnh đã che có được hiển thị trên cổng không.</summary>
    [NotMapped]
    public bool IsShownOnPortal =>
        (Status == RedactionStatus.Redacted || Status == RedactionStatus.NotNeeded) && RedactedUrlList.Count > 0;
}
