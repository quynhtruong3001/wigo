namespace Wigo.ViewModels;

using System.ComponentModel.DataAnnotations;
using Wigo.Models.Enums;

public class ProjectEditViewModel
{
    [Required(ErrorMessage = "Tên dự án là bắt buộc.")]
    [StringLength(200, ErrorMessage = "Tên dự án không được quá 200 ký tự.")]
    public int Id { get; set; }

    [Required(ErrorMessage = "Tên dự án là bắt buộc.")]
    [StringLength(200, ErrorMessage = "Tên dự án không được quá 200 ký tự.")]
    public string Name { get; set; } = string.Empty;

    [StringLength(500, ErrorMessage = "Mô tả không được quá 500 ký tự.")]
    public string? Description { get; set; }

    [Required(ErrorMessage = "Ngân sách là bắt buộc.")]
    [Range(0.01, double.MaxValue, ErrorMessage = "Ngân sách phải lớn hơn 0.")]
    public decimal TotalBudget { get; set; }

    [Required]
    [StringLength(3, ErrorMessage = "Mã tiền tệ không được quá 3 ký tự.")]
    public string Currency { get; set; } = "VNĐ";

    [Required]
    public ProjectStatus Status { get; set; } = ProjectStatus.Active;
}