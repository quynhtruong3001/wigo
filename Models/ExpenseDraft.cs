using System.ComponentModel.DataAnnotations;

namespace Wigo.Models;

/// <summary>
/// Giao dịch đang nhập dở của một thành viên (trang Nộp giao dịch). Bảng riêng, KHÔNG phải trạng thái của Expense,
/// nên nháp không lọt vào sổ, báo cáo, cảnh báo hay cổng công khai. Ảnh nằm ở App_Data/drafts/{Id}, ngoài wwwroot.
/// </summary>
public class ExpenseDraft
{
    public Guid Id { get; set; }
    public int ProjectId { get; set; }
    public Project? Project { get; set; }
    /// <summary>NameIdentifier của người nhập; chỉ người này đọc/sửa/xóa được nháp.</summary>
    [Required, StringLength(450)] public string UserId { get; set; } = "";
    /// <summary>Trạng thái form như trang đang giữ: trường, kết quả OCR, mục xác nhận...</summary>
    public string FormJson { get; set; } = "{}";
    /// <summary>Danh sách file nháp (List&lt;DraftFile&gt; dạng JSON).</summary>
    public string FilesJson { get; set; } = "[]";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Bộ nhớ đệm kết quả OCR thành công theo (SHA-256 ảnh, model key). Phòng thử OCR không dùng bảng này.</summary>
public class OcrCacheEntry
{
    public int Id { get; set; }
    [Required, StringLength(64)] public string ImageSha256 { get; set; } = "";
    [Required, StringLength(100)] public string ModelKey { get; set; } = "";
    public string ResultJson { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}
