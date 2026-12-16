namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;

/// <summary>Cài đặt dạng khóa–giá trị do quản trị đổi lúc chạy (vd. model OCR mặc định).</summary>
public class AppSetting
{
    [Key, StringLength(100)]
    public string Key { get; set; } = "";

    [StringLength(500)]
    public string? Value { get; set; }

    public DateTime UpdatedAt { get; set; }

    [StringLength(450)]
    public string? UpdatedByUserId { get; set; }
}
