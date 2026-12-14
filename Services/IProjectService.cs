using Wigo.ViewModels;
using Wigo.Models.Enums;

namespace Wigo.Services;

public interface IProjectService
{
    Task<ProjectListIndexViewModel> GetProjectsAsync();
    Task<ProjectDetailsViewModel?> GetProjectDetailsAsync(int? id);
    Task<ProjectCreateViewModel> GetProjectForCreateAsync();
    Task<bool> CreateProjectAsync(ProjectCreateViewModel model);
    Task<ProjectEditViewModel?> GetProjectForEditAsync(int? id);
    Task<bool> UpdateProjectAsync(int id, ProjectEditViewModel model);
    Task<bool> UpdateProjectStatusAsync(int? id, ProjectStatus status);
    Task<(bool Success, string Message)> ToggleArchiveAsync(int id);
}