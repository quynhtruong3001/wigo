namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

/// <summary>Hạng mục ngân sách (tranbaoanh BudgetCategory). Spent is computed from recorded expenses.</summary>
public class BudgetCategory
{
    [Key]
    public int Id { get; set; }

    [Required]
    public int ProjectId { get; set; }

    [ForeignKey("ProjectId")]
    public virtual Project Project { get; set; } = null!;

    [Required]
    [StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [Column(TypeName = "decimal(18,2)")]
    public decimal Total { get; set; }

    [StringLength(9)]
    public string Color { get; set; } = "#5f31a8";

    public int SortOrder { get; set; }
}
