namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// "Lịch sử thao tác" — append-only trail of who did what and when.
/// Available on every plan (Free / Pro / Business).
/// </summary>
public class AuditLog
{
    [Key]
    public long Id { get; set; }

    public int? ProjectId { get; set; }

    public int? ExpenseId { get; set; }

    /// <summary>submitted | resubmitted | approved | needs_more | rejected | project_created | project_updated |
    /// project_archived | project_reopened | public_on | public_off | submissions_on | submissions_off |
    /// category_added | funding_added | access_granted | access_changed | access_removed | report_exported | flagged</summary>
    [Required, StringLength(40)]
    public string Action { get; set; } = string.Empty;

    [StringLength(150)]
    public string? ActorName { get; set; }

    [StringLength(450)]
    public string? ActorUserId { get; set; }

    /// <summary>member | lead | approver | viewer | system | public</summary>
    [StringLength(20)]
    public string? ActorRole { get; set; }

    [StringLength(1000)]
    public string? Detail { get; set; }

    [StringLength(45)]
    public string? IpAddress { get; set; }

    /// <summary>UTC.</summary>
    public DateTime CreatedAt { get; set; }
}
