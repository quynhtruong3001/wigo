namespace Wigo.ViewModels;

using System.ComponentModel.DataAnnotations;
using Wigo.Models.Enums;

public class ExpenseReviewViewModel
{
    public int Id { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "VNĐ";
    public string Description { get; set; } = string.Empty;
    public ExpenseStatus Status { get; set; }
    public string StatusLabel { get; set; } = string.Empty;
    public string CreatedDateFormatted { get; set; } = string.Empty;

    [Required]
    public ExpenseStatus NewStatus { get; set; }
}