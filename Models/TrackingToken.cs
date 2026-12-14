namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

public class TrackingToken
{
    [Key]
    public int Id { get; set; }

    [Required]
    [StringLength(128)]
    public string Token { get; set; } = string.Empty;

    [ForeignKey("UserId")]
    public string? UserId { get; set; }

    [ForeignKey("ExpenseId")]
    public int? ExpenseId { get; set; }

    [Required]
    public DateTime ExpiresAt { get; set; }

    public DateTime? UsedAt { get; set; }

    [StringLength(45)]
    public string? IpAddress { get; set; }

    [StringLength(500)]
    public string? UserAgent { get; set; }

    public virtual User? User { get; set; }

    public virtual Expense? Expense { get; set; }
}