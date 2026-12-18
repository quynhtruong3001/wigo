using System.ComponentModel.DataAnnotations;

namespace Wigo.ViewModels;

/// <summary>
/// Đăng nhập thành viên bằng số điện thoại hoặc email + mật khẩu. Biểu mẫu đi qua các bước (<see cref="Step"/>):
/// identify → (login | register | setpassword). Số điện thoại mới đăng ký bằng số + họ tên + mật khẩu.
/// </summary>
public class MemberLoginViewModel
{
    public const string StepIdentify = "identify";
    public const string StepLogin = "login";
    public const string StepRegister = "register";
    public const string StepSetPassword = "setpassword";

    [Required(ErrorMessage = "Vui lòng nhập số điện thoại hoặc email.")]
    [Display(Name = "Số điện thoại hoặc email")]
    public string Identifier { get; set; } = string.Empty;

    public string Step { get; set; } = StepIdentify;

    [Display(Name = "Họ và tên")]
    public string? FullName { get; set; }

    [DataType(DataType.Password)]
    [Display(Name = "Mật khẩu")]
    public string? Password { get; set; }

    [DataType(DataType.Password)]
    [Display(Name = "Nhập lại mật khẩu")]
    public string? ConfirmPassword { get; set; }

    /// <summary>Where to go after sign-in (e.g. the project link from the QR code). Defaults to Expenses/Create.</summary>
    public string? ReturnUrl { get; set; }
}
