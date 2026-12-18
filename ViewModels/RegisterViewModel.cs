namespace Wigo.ViewModels;

using System.ComponentModel.DataAnnotations;

public class RegisterViewModel
{
    [Required]
    [Display(Name = "Tên của bạn")]
    public string Name { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [Required]
    [StringLength(100, ErrorMessage = "Mật khẩu phải có ít nhất {2} ký tự.", MinimumLength = 6)]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [DataType(DataType.Password)]
    [Display(Name = "Xác nhận mật khẩu")]
    [Compare("Password", ErrorMessage = "Mật khẩu và xác nhận mật khẩu không khớp.")]
    public string ConfirmPassword { get; set; } = string.Empty;

    /// <summary>Chỉ nhận FinanceLead | Member | Sponsor (kiểm lại ở AccountController.Register).</summary>
    [Display(Name = "Vai trò")]
    public string Role { get; set; } = "FinanceLead";

    /// <summary>Đường dẫn nội bộ quay lại sau khi đăng ký (ví dụ trang /Join/{token}); chỉ chấp nhận đường dẫn local.</summary>
    public string? ReturnUrl { get; set; }
}