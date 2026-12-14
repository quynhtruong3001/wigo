using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Models;
using Wigo.Models.Enums;
using Wigo.ViewModels;

namespace Wigo.Services;

public class ProjectService : IProjectService
{
    private readonly WigoDbContext _ctx;

    public ProjectService(WigoDbContext ctx)
    {
        _ctx = ctx;
    }

    public async Task<ProjectListIndexViewModel> GetProjectsAsync()
    {
        var projects = await _ctx.Projects
            .Include(p => p.Expenses)
            .Select(p => new ProjectListViewModel
            {
                Id = p.Id,
                Name = p.Name,
                Description = p.Description,
                Budget = p.Budget,
                Status = p.Status,
                StatusLabel = p.Status == ProjectStatus.Active ? "Hoạt động" : p.Status == ProjectStatus.Preparing ? "Đang chuẩn bị" : p.Status == ProjectStatus.Closed ? "Đã đóng" : "Không xác định",
                ExpenseCount = p.Expenses.Count,
                PendingCount = p.Expenses.Count(e => e.Status == ExpenseStatus.Pending || e.Status == ExpenseStatus.NeedsMore),
                CreatedDate = p.CreatedDate,
                ArchivedAt = p.ArchivedAt,
                UsedBudget = p.Expenses.Sum(e => e.Amount)
            })
            .ToListAsync();

        var vm = new ProjectListIndexViewModel
        {
            Projects = projects,
            TotalBudget = projects.Sum(p => p.Budget),
            TotalAllocated = projects.Sum(p => p.UsedBudget)
        };

        return vm;
    }

    public async Task<ProjectDetailsViewModel?> GetProjectDetailsAsync(int? id)
    {
        if (id == null) return null;

        var project = await _ctx.Projects
            .Include(p => p.Expenses)
            .FirstOrDefaultAsync(p => p.Id == id.Value);

        if (project == null) return null;

        var expenseIdList = project.Expenses.Select(e => e.Id).ToList();
        var primaryToken = await _ctx.TrackingTokens
            .Where(t => expenseIdList.Contains(t.ExpenseId.GetValueOrDefault()))
            .Select(t => t.Token)
            .FirstOrDefaultAsync() ?? "N/A";

        var vm = new ProjectDetailsViewModel
        {
            Id = project.Id,
            Name = project.Name,
            Description = project.Description,
            Budget = project.Budget,
            Status = project.Status,
            CreatedDate = project.CreatedDate,
            UsedBudget = project.Expenses.Sum(e => e.Amount),
            Expenses = project.Expenses.Select(e => new PublicExpenseViewModel
            {
                Id = e.Id,
                Description = e.Description ?? string.Empty,
                Amount = e.Amount,
                Currency = e.Currency,
                Status = e.Status,
                CreatedDate = e.CreatedDate
            }).ToList(),
            TrackingToken = primaryToken
        };

        return vm;
    }
    public async Task<ProjectCreateViewModel> GetProjectForCreateAsync()
    {
        return await Task.FromResult(new ProjectCreateViewModel());
    }

    public async Task<bool> CreateProjectAsync(ProjectCreateViewModel model)
    {
        if (model == null) return false;

        var project = new Project
        {
            Name = model.Name,
            Description = model.Description,
            Budget = model.Budget,
            Status = model.Status,
            CreatedDate = DateTime.UtcNow,
            CreatedByUserId = null
        };

        _ctx.Projects.Add(project);
        await _ctx.SaveChangesAsync();

        return true;
    }

    public async Task<ProjectEditViewModel?> GetProjectForEditAsync(int? id)
    {
        if (id == null) return null;

        var project = await _ctx.Projects
            .FirstOrDefaultAsync(p => p.Id == id.Value);

        if (project == null) return null;

        var vm = new ProjectEditViewModel
        {
            Id = project.Id,
            Name = project.Name,
            Description = project.Description,
            TotalBudget = project.Budget,
            Currency = "VNĐ",
            Status = project.Status
        };

        return vm;
    }

    public async Task<bool> UpdateProjectAsync(int id, ProjectEditViewModel model)
    {
        var project = await _ctx.Projects.FirstOrDefaultAsync(p => p.Id == id);
        if (project == null) return false;

        project.Name = model.Name;
        project.Description = model.Description;
        project.Budget = model.TotalBudget;
        project.Status = model.Status;

        await _ctx.SaveChangesAsync();

        return true;
    }

    public async Task<bool> UpdateProjectStatusAsync(int? id, ProjectStatus status)
    {
        if (id == null) return false;

        var project = await _ctx.Projects.FirstOrDefaultAsync(p => p.Id == id.Value);
        if (project == null) return false;

        project.Status = status;
        await _ctx.SaveChangesAsync();

        return true;
    }

    public async Task<(bool Success, string Message)> ToggleArchiveAsync(int id)
    {
        var project = await _ctx.Projects.FindAsync(id);
        if (project == null) return (false, "Không tìm thấy dự án.");

        bool isClosing = project.Status != ProjectStatus.Closed;
        project.Status = isClosing ? ProjectStatus.Closed : ProjectStatus.Active;
        project.IsArchived = isClosing;
        project.ArchivedAt = isClosing ? DateTime.UtcNow : null;

        await _ctx.SaveChangesAsync();

        var msg = isClosing
            ? $"Đã đóng sổ và lưu trữ dự án \"{project.Name}\". Link cổng minh bạch vẫn hoạt động."
            : $"Đã mở lại dự án \"{project.Name}\".";

        return (true, msg);
    }
}