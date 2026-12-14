using System.ComponentModel.DataAnnotations;

namespace Wigo.ViewModels;

/// <summary>Member sign-in by phone number (no SMS for now). First-time numbers are asked for a name.</summary>
public class MemberLoginViewModel
{
    [Required(ErrorMessage = "Vui lòng nhập số điện thoại.")]
    [Display(Name = "Số điện thoại")]
    public string PhoneNumber { get; set; } = string.Empty;

    /// <summary>True after the phone was not found: the form then shows the name field.</summary>
    public bool IsNewUser { get; set; }

    [Display(Name = "Họ và tên")]
    public string? FullName { get; set; }

    /// <summary>Where to go after sign-in (e.g. the project link from the QR code). Defaults to Expenses/Create.</summary>
    public string? ReturnUrl { get; set; }
}
