using System.ComponentModel.DataAnnotations;

namespace Wigo.Models;

/// <summary>Kết quả phân loại một file chứng từ bằng model "decisions" (1w33), theo SHA-256 của FILE GỐC.</summary>
public class DocumentCheck
{
    public int Id { get; set; }
    [MaxLength(64)] public string FileSha256 { get; set; } = "";
    [MaxLength(100)] public string ModelId { get; set; } = "";
    /// <summary>receipt | bank_transfer | other</summary>
    [MaxLength(20)] public string Kind { get; set; } = "";
    public double POther { get; set; }
    public double PEvidence { get; set; }
    public bool Suspicious { get; set; }
    public DateTime CreatedAt { get; set; }
}
