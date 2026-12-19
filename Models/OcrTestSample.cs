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

    /// <summary>Các loại thông tin nhạy cảm của vùng che (cùng bộ với RedactionSuggestService).</summary>
    public static readonly string[] RedactionKinds =
        ["account_number", "phone", "id_number", "address", "email", "qr_code", "signature", "person_name"];
    public static string RedactionKindLabel(string kind) => kind switch
    {
        "account_number" => "Số tài khoản / thẻ", "phone" => "Số điện thoại", "id_number" => "Số CCCD / giấy tờ",
        "address" => "Địa chỉ", "email" => "Email", "qr_code" => "Mã QR / mã vạch", "signature" => "Chữ ký",
        "person_name" => "Tên cá nhân", _ => kind
    };

    public int Id { get; set; }
    [Required, StringLength(100)] public string Label { get; set; } = "";
    [Required, StringLength(20)] public string Kind { get; set; } = "";
    [Column(TypeName = "decimal(18,0)")] public decimal? ExpectedAmount { get; set; }
    /// <summary>Giảm giá đúng (số nguyên dương); 0 = hóa đơn không có giảm giá; null = không chấm.</summary>
    [Column(TypeName = "decimal(18,0)")] public decimal? ExpectedDiscount { get; set; }
    /// <summary>Tạm tính đúng (số nguyên); null = không chấm.</summary>
    [Column(TypeName = "decimal(18,0)")] public decimal? ExpectedSubtotal { get; set; }
    /// <summary>JSON mảng { kind, amount } các dòng điều chỉnh đúng (amount có dấu); null = không chấm, [] = hóa đơn không có điều chỉnh.</summary>
    [Column(TypeName = "nvarchar(MAX)")] public string? ExpectedAdjustmentsJson { get; set; }
    /// <summary>JSON mảng { quantity, lineTotal } các món đúng; null = không chấm (chỉ bộ mẫu chuẩn có).</summary>
    [Column(TypeName = "nvarchar(MAX)")] public string? ExpectedItemsJson { get; set; }
    /// <summary>
    /// JSON mảng { kind, x, y, w, h } các vùng thông tin nhạy cảm đúng trên ảnh (0..1, gốc trên trái, theo cả trang ảnh);
    /// null = không chấm, [] = ảnh không có thông tin nhạy cảm.
    /// </summary>
    [Column(TypeName = "nvarchar(MAX)")] public string? ExpectedRedactionsJson { get; set; }
    /// <summary>Khóa trong answers.json nếu mẫu được nhập từ bộ mẫu chuẩn; null với mẫu thêm tay.</summary>
    [StringLength(100)] public string? StandardKey { get; set; }
    public DateOnly? ExpectedDate { get; set; }
    [StringLength(200)] public string? ExpectedMerchant { get; set; }
    [StringLength(100)] public string? ExpectedInvoiceNumber { get; set; }
    [StringLength(500)] public string? Note { get; set; }
    [Required, StringLength(100)] public string StoredFileName { get; set; } = "";
    [Required, StringLength(50)] public string ContentType { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    [StringLength(450)] public string? CreatedByUserId { get; set; }
}
