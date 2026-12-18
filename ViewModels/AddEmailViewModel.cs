using System.ComponentModel.DataAnnotations;

namespace Wigo.ViewModels;

public class AddEmailViewModel
{
    [Required(ErrorMessage = "Vui lòng nhập email.")]
    [EmailAddress(ErrorMessage = "Email không hợp lệ.")]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;
}
