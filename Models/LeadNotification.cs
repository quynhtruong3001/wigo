namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;

/// <summary>In-app notification for the people who approve a project (bell in the dashboard header).</summary>
public class LeadNotification
{
    [Key]
    public long Id { get; set; }

    public int ProjectId { get; set; }

    public int? ExpenseId { get; set; }

    /// <summary>1w32: khác null = thông báo riêng cho một tài khoản (nhà tài trợ), không hiện ở chuông của người quản lý.</summary>
    [StringLength(450)]
    public string? TargetUserId { get; set; }

    /// <summary>anomaly | submitted | resubmitted | sponsor_* (1w32)</summary>
    [Required, StringLength(30)]
    public string Kind { get; set; } = "anomaly";

    [Required, StringLength(200)]
    public string Title { get; set; } = string.Empty;

    /// <summary>Rule reasons, one per line.</summary>
    [StringLength(2000)]
    public string? Message { get; set; }

    /// <summary>Who uploaded the transaction.</summary>
    [StringLength(150)]
    public string? UploaderName { get; set; }

    /// <summary>UTC time of the upload.</summary>
    public DateTime UploadedAt { get; set; }

    [StringLength(45)]
    public string? UploaderIp { get; set; }

    /// <summary>high | medium | info</summary>
    [StringLength(10)]
    public string Severity { get; set; } = "medium";

    public DateTime CreatedAt { get; set; }

    public DateTime? ReadAt { get; set; }
}
