namespace Wigo.ViewModels;

using System.ComponentModel.DataAnnotations;
using Wigo.Models.Enums;

public class ExpenseEditViewModel
{
    public int Id { get; set; }

    [Required]
    public int ProjectId { get; set; }

    [Required]
    [Range(0.01, double.MaxValue, ErrorMessage = "Số tiền phải lớn hơn 0.")]
    public decimal Amount { get; set; }

    [Required]
    [StringLength(3)]
    public string Currency { get; set; } = "VNĐ";

    [Required]
    [StringLength(500)]
    public string Description { get; set; } = string.Empty;

    [Required]
    public ExpenseStatus Status { get; set; } = ExpenseStatus.Pending;

    public string? ProjectName { get; set; }
}