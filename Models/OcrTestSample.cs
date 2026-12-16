using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Wigo.Models;

public class OcrTestSample
{
    public static readonly string[] Kinds = ["in", "viet-tay", "chuyen-khoan"];
    public static string KindLabel(string kind) => kind switch
    {
        "in" => "In", "viet-tay" => "Viết tay", "chuyen-khoan" => "Chuyển khoản", _ => kind
    };

    public int Id { get; set; }
    [Required, StringLength(100)] public string Label { get; set; } = "";
    [Required, StringLength(20)] public string Kind { get; set; } = "";
    [Column(TypeName = "decimal(18,0)")] public decimal? ExpectedAmount { get; set; }
    /// <summary>Giảm giá đúng (số nguyên dương); 0 = hóa đơn không có giảm giá; null = không chấm.</summary>
    [Column(TypeName = "decimal(18,0)")] public decimal? ExpectedDiscount { get; set; }
    public DateOnly? ExpectedDate { get; set; }
    [StringLength(200)] public string? ExpectedMerchant { get; set; }
    [StringLength(100)] public string? ExpectedInvoiceNumber { get; set; }
    [StringLength(500)] public string? Note { get; set; }
    [Required, StringLength(100)] public string StoredFileName { get; set; } = "";
    [Required, StringLength(50)] public string ContentType { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    [StringLength(450)] public string? CreatedByUserId { get; set; }
}
