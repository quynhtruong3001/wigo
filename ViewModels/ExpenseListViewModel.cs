namespace Wigo.ViewModels;

using System.Collections.Generic;
using Wigo.Models.Enums;

public class ExpenseListViewModel
{
    public List<ExpenseItemViewModel> Expenses { get; set; } = new();
    public int ProjectId { get; set; }
    public string? ProjectName { get; set; }
    public ExpenseStatus? FilterStatus { get; set; }
    public string? FilterDateRange { get; set; }
}

public class ExpenseItemViewModel
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "VNĐ";
    public string Description { get; set; } = string.Empty;
    public string ReceiptUrl { get; set; } = string.Empty;

    public string DocumentType { get; set; } = string.Empty;

    public ExpenseStatus Status { get; set; }
    public string StatusLabel { get; set; } = string.Empty;
    public string StatusColor { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; }
    public string CreatedDateFormatted { get; set; } = string.Empty;
}