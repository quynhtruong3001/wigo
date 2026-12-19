namespace Wigo.Models;

using Microsoft.AspNetCore.Identity;
using System.ComponentModel.DataAnnotations;

public class User : IdentityUser
{
    [Required]
    [StringLength(256)]
    public override string? UserName { get; set; } = string.Empty;
    [StringLength(100)]
    public string? FullName { get; set; }

    /// <summary>Tài khoản do quản trị viên tạo hoặc đặt lại mật khẩu tạm: bắt buộc đổi mật khẩu ở lần đăng nhập kế tiếp.</summary>
    public bool MustChangePassword { get; set; }

    /// <summary>Số lần đăng nhập thành công (đăng ký tính là lần 1). Thành viên chưa có email phải bổ sung email muộn nhất ở lần đăng nhập thứ 2.</summary>
    public int LoginCount { get; set; }

    /// <summary>
    /// 1w36: tài khoản demo cho giám khảo. Mật khẩu lấy từ cấu hình Seed:DemoPassword (đặt lại mỗi lần seed);
    /// bị giới hạn dùng (Demo:Limits:*) và không đổi được mật khẩu / email / SĐT, không tạo / xóa dự án, không tạo link mời / link nộp.
    /// </summary>
    public bool IsDemo { get; set; }

    /// <summary>1w39: thời điểm người dùng xem xong hoặc bỏ qua tour chào mừng (null = chưa xem, tour tự mở ở trang tiếp theo). reset-demo đặt lại về null cho tài khoản demo.</summary>
    public DateTime? TourSeenAt { get; set; }

    [Required]
    [EmailAddress]
    public override string? Email { get; set; } = string.Empty;

    [Required]
    [StringLength(256)]
    public override string? NormalizedUserName { get; set; } = string.Empty;

    [Required]
    [StringLength(256)]
    public override string? NormalizedEmail { get; set; } = string.Empty;
}