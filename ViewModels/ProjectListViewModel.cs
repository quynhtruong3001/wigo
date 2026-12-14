namespace Wigo.ViewModels;

using System.ComponentModel.DataAnnotations;
using Wigo.Models.Enums;

public class ProjectListViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Budget { get; set; }
    public ProjectStatus Status { get; set; }
    public string StatusLabel { get; set; } = string.Empty;
    public int ExpenseCount { get; set; }
    public int PendingCount { get; set; }
    public DateTime CreatedDate { get; set; }
    public DateTime? ArchivedAt { get; set; }
    public decimal UsedBudget { get; set; }
    public decimal RemainingBudget => Budget - UsedBudget;
    public double ProgressPercent => Budget > 0 ? (double)(UsedBudget / Budget * 100) : 0;
}

public class ProjectListIndexViewModel
{
    public List<ProjectListViewModel> Projects { get; set; } = new();
    public decimal TotalBudget { get; set; }
    public decimal TotalAllocated { get; set; }
}