using Wigo.ViewModels;
using Wigo.Models.Enums;

namespace Wigo.Services;

public interface IExpenseService
{
    Task<ExpenseListViewModel> GetExpensesAsync(int? projectId, ExpenseStatus? status, string? type);
    Task<List<object>> GetProjectsForDropdownAsync(HashSet<int>? allowedProjectIds = null);
    Task<bool> CreateExpenseAsync(ExpenseCreateViewModel model);
    Task<(bool Success, string? ErrorMessage)> CreateExpenseWithValidationAsync(ExpenseCreateViewModel model);
    Task<ExpenseItemViewModel?> GetExpenseDetailsAsync(int? id);
    Task<(ExpenseEditViewModel vm, List<object> projects)?> GetExpenseForEditAsync(int? id, HashSet<int>? allowedProjectIds = null);
    Task<bool> UpdateExpenseAsync(int id, ExpenseEditViewModel model);
    Task<bool> DeleteExpenseAsync(int id);
    Task<ExpenseReviewViewModel?> GetExpenseForReviewAsync(int? id);
    Task<bool> UpdateExpenseStatusAsync(int id, ExpenseReviewViewModel model);
}