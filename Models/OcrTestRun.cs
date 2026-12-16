using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Wigo.Models;

public class OcrTestRun
{
    public int Id { get; set; }
    [StringLength(20)] public string Mode { get; set; } = "";
    [StringLength(20)] public string Status { get; set; } = "running";
    [StringLength(1000)] public string ModelKeys { get; set; } = "";
    [StringLength(4000)] public string SampleIds { get; set; } = "";
    public int TotalCalls { get; set; }
    [Column(TypeName = "decimal(18,6)")] public decimal EstimatedCostUsd { get; set; }
    [Column(TypeName = "decimal(18,6)")] public decimal CostCapUsd { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    [StringLength(450)] public string? CreatedByUserId { get; set; }
    public List<OcrTestResult> Results { get; set; } = [];
}
