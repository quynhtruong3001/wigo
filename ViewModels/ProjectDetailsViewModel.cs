using System;
using System.Collections.Generic;
using Wigo.Models.Enums;

namespace Wigo.ViewModels;

public class ProjectDetailsViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Organization { get; set; } = "Nhóm Nắng Ấm";
    public decimal Budget { get; set; }
    public decimal Spent { get; set; }
    public decimal UsedBudget { get; set; }
    
    public int PendingCount { get; set; }
    public int RecordedCount { get; set; }
    public int FundingSourcesCount { get; set; }
    
    // Sửa từ string sang ProjectStatus Enum
    public ProjectStatus Status { get; set; } 
    
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public DateTime CreatedDate { get; set; }
    
    public string? TrackingToken { get; set; }

    // Helpers cho View
    public string CreatedDateFormatted => CreatedDate.ToString("dd/MM/yyyy");
    
    public string StatusLabel => Status switch
    {
        ProjectStatus.Active => "Đang hoạt động",
        ProjectStatus.Preparing => "Đang chuẩn bị",
        ProjectStatus.Closed => "Đã lưu trữ",
        _ => "Không xác định"
    };

    // Lists
    public List<FundingSourceViewModel> FundingSources { get; set; } = new();
    public List<CategoryProgressViewModel> Categories { get; set; } = new();
    public List<PendingExpenseViewModel> PendingExpenses { get; set; } = new();
    public List<PublicExpenseViewModel> Expenses { get; set; } = new();
}

public class FundingSourceViewModel
{
    public string Name { get; set; } = string.Empty;
    public decimal Amount { get; set; }
}

public class CategoryProgressViewModel
{
    public string Name { get; set; } = string.Empty;
    public decimal Total { get; set; }
    public decimal Spent { get; set; }
    public string ColorHex { get; set; } = "#7145e7";
}

public class PendingExpenseViewModel
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Submitter { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Status { get; set; } = "pending";
}