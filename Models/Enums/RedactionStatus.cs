namespace Wigo.Models.Enums;

/// <summary>Trạng thái che thông tin của một file chứng từ trước khi lên cổng minh bạch.</summary>
public enum RedactionStatus
{
    /// <summary>Chờ che.</summary>
    Pending = 0,

    /// <summary>Đã che (có ảnh đã che).</summary>
    Redacted = 1,

    /// <summary>Không cần che (vẫn có ảnh xuất lại sạch metadata, không ô che).</summary>
    NotNeeded = 2,

    /// <summary>Không công khai file này.</summary>
    NotPublic = 3
}
