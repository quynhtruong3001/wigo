namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// 1w36: bộ đếm sử dụng theo NGÀY (giờ Việt Nam) của một tài khoản demo, lưu trong database để SuperAdmin xem và đặt lại được.
/// Mỗi (UserId, Date) một dòng. Chỉ tài khoản <see cref="User.IsDemo"/> mới có dòng ở đây.
/// </summary>
public class DemoUsageCounter
{
    [Key]
    public int Id { get; set; }

    [Required, StringLength(450)]
    public string UserId { get; set; } = string.Empty;

    /// <summary>Ngày theo giờ Việt Nam (chỉ phần ngày).</summary>
    public DateTime Date { get; set; }

    /// <summary>Số lần gọi mô hình AI (OCR, gợi ý che, kiểm file) đã dùng.</summary>
    public int AiCalls { get; set; }

    /// <summary>Số giao dịch đã nộp.</summary>
    public int Submissions { get; set; }

    /// <summary>Số file đã tải lên.</summary>
    public int Files { get; set; }

    /// <summary>Tổng dung lượng file đã tải lên (byte).</summary>
    public long Bytes { get; set; }
}
