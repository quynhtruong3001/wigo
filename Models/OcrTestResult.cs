using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Wigo.Models;

public class OcrTestResult
{
    public int Id { get; set; }
    public int RunId { get; set; }
    public OcrTestRun Run { get; set; } = null!;
    public int SampleId { get; set; }
    public OcrTestSample Sample { get; set; } = null!;
    [StringLength(100)] public string ModelKey { get; set; } = "";
    [StringLength(200)] public string? ModelId { get; set; }
    public bool IsFallback { get; set; }
    [StringLength(500)] public string? Message { get; set; }
    [StringLength(200)] public string? Merchant { get; set; }
    [StringLength(20)] public string? TransactionDate { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal? Amount { get; set; }
    [StringLength(100)] public string? InvoiceNumber { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal? Subtotal { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal? DiscountAmount { get; set; }
    [StringLength(200)] public string? DiscountNote { get; set; }
    /// <summary>JSON mảng { name, quantity, unitPrice } các món model đọc được; null với kết quả cũ.</summary>
    [Column(TypeName = "nvarchar(MAX)")] public string? ItemsJson { get; set; }
    /// <summary>JSON mảng các dòng điều chỉnh model đọc được (Kind, Label, Amount, Rate, Included); null nếu model không trả.</summary>
    [Column(TypeName = "nvarchar(MAX)")] public string? AdjustmentsJson { get; set; }
    public int AmountConfidence { get; set; }
    public int DateConfidence { get; set; }
    public int MerchantConfidence { get; set; }
    public int InvoiceConfidence { get; set; }
    public bool? AmountCorrect { get; set; }
    public bool? DateCorrect { get; set; }
    public bool? MerchantCorrect { get; set; }
    public bool? InvoiceCorrect { get; set; }
    public bool? DiscountCorrect { get; set; }
    /// <summary>Tạm tính đúng; null khi mẫu không có đáp án tạm tính.</summary>
    public bool? SubtotalCorrect { get; set; }
    /// <summary>Chấm các dòng điều chỉnh (khớp theo loại + số tiền có dấu); null khi mẫu không có đáp án.</summary>
    public int? AdjustmentsMatched { get; set; }
    public int? AdjustmentsExpected { get; set; }
    public int? AdjustmentsExtra { get; set; }
    /// <summary>Khớp hết các dòng đúng và không thừa dòng nào.</summary>
    public bool? AdjustmentsCorrect { get; set; }
    /// <summary>Chấm các món (khớp theo số lượng + thành tiền); null khi mẫu không có đáp án.</summary>
    public int? ItemsMatched { get; set; }
    public int? ItemsExpected { get; set; }
    public int? ItemsExtra { get; set; }
    public bool? ItemsCorrect { get; set; }
    public long ElapsedMs { get; set; }
    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }
    [Column(TypeName = "decimal(18,6)")] public decimal? CostUsd { get; set; }
    [StringLength(20)] public string? ErrorKind { get; set; }
    public DateTime CreatedAt { get; set; }
}
