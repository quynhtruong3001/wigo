namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Wigo.Models.Enums;

public class Report
{
    [Key]
    public int Id { get; set; }

    [Required]
    [StringLength(200)]
    public string Name { get; set; } = string.Empty;

    [Required]
    public ReportFormat Format { get; set; }

    [Required]
    public DateTime GeneratedDate { get; set; }

    [ForeignKey("GeneratedByUser")]
    public string? GeneratedByUserId { get; set; }

    [StringLength(500)]
    public string? FilePath { get; set; }

    [Column(TypeName = "nvarchar(MAX)")]
    public string Parameters { get; set; } = string.Empty;

    public virtual User GeneratedByUser { get; set; } = null!;
}