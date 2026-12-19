using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Helpers;
using Wigo.Models;
using Wigo.Models.Enums;
using Wigo.ViewModels;
using System.Security.Cryptography;
namespace Wigo.Services;

public class ExpenseService : IExpenseService
{
    private readonly WigoDbContext _ctx;
    private readonly IWebHostEnvironment _env;

    public ExpenseService(WigoDbContext ctx, IWebHostEnvironment env)
    {
        _ctx = ctx;
        _env = env;
    }
    public async Task<ExpenseListViewModel> GetExpensesAsync(int? projectId, ExpenseStatus? status, string? type)
    {
        var query = _ctx.Expenses
            .Include(e => e.Project)
            .AsQueryable();

        if (projectId.HasValue && projectId.Value > 0)
            query = query.Where(e => e.ProjectId == projectId.Value);

        if (status.HasValue)
            query = query.Where(e => e.Status == status.Value);

        if (!string.IsNullOrEmpty(type))
        {
            if (type.Equals("thu", StringComparison.OrdinalIgnoreCase))
                query = query.Where(e => e.Amount > 0);
            else if (type.Equals("chi", StringComparison.OrdinalIgnoreCase))
                query = query.Where(e => e.Amount < 0);
        }

        var expenses = await query
            .Select(e => new ExpenseItemViewModel
            {
                Id = e.Id,
                ProjectId = e.ProjectId,
                ProjectName = e.Project == null ? "N/A" : e.Project.Name,
                Amount = e.Amount,
                Currency = e.Currency,
                Description = e.Description ?? string.Empty,
                ReceiptUrl = e.ReceiptUrl ?? string.Empty,
                Status = e.Status,
                StatusLabel = e.Status == ExpenseStatus.Pending ? "Đang chờ" :
                            e.Status == ExpenseStatus.NeedsMore ? "Cần bổ sung" :
                            e.Status == ExpenseStatus.Recorded ? "Đã ghi" :
                            e.Status == ExpenseStatus.Rejected ? "Bị từ chối" : "Không xác định",
                StatusColor = e.Status == ExpenseStatus.Pending ? "bg-orange-100 text-orange-800" :
                              e.Status == ExpenseStatus.NeedsMore ? "bg-orange-100 text-orange-800" :
                              e.Status == ExpenseStatus.Recorded ? "bg-green-100 text-green-800" :
                              e.Status == ExpenseStatus.Rejected ? "bg-red-100 text-red-800" :
                              "bg-gray-100 text-gray-800",
                CreatedDate = e.CreatedDate,
                CreatedDateFormatted = e.CreatedDate.ToString("dd/MM/yyyy")
            })
            .ToListAsync();

        var vm = new ExpenseListViewModel
        {
            Expenses = expenses,
            ProjectId = projectId ?? 0,
            FilterStatus = status
        };

        return vm;
    }

    /// <summary>allowedProjectIds = dự án người dùng được duyệt (null = tất cả, cho Admin).</summary>
    public async Task<List<object>> GetProjectsForDropdownAsync(HashSet<int>? allowedProjectIds = null)
    {
        return await _ctx.Projects
            .Where(p => allowedProjectIds == null || allowedProjectIds.Contains(p.Id))
            .Select(p => new { p.Id, p.Name })
            .ToListAsync<object>();
    }

    public async Task<bool> CreateExpenseAsync(ExpenseCreateViewModel model)
    {
        var (success, _) = await CreateExpenseWithValidationAsync(model);
        return success;
    }
    public async Task<(bool Success, string? ErrorMessage)> CreateExpenseWithValidationAsync(ExpenseCreateViewModel model)
    {
        var targetProjectId = model.ProjectId > 0 ? model.ProjectId : 1;
        var project = await _ctx.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == targetProjectId);
        if (project == null)
            return (false, "Dự án không tồn tại.");
        if (project.IsArchived)
            return (false, $"Dự án \"{project.Name}\" đã đóng sổ và lưu trữ, không nhận chứng từ mới.");
        string? receiptUrl = null;

        if (model.ReceiptFile != null && model.ReceiptFile.Count > 0)
        {
            var uploadsFolder = Path.Combine(_env.WebRootPath, "uploads", "receipts");
            if (!Directory.Exists(uploadsFolder)) Directory.CreateDirectory(uploadsFolder);

            foreach (var file in model.ReceiptFile)
            {
                if (file.Length <= 0) continue;

                using var sha256 = SHA256.Create();
                await using var readStream = file.OpenReadStream();
                var hashHex = Convert.ToHexString(await sha256.ComputeHashAsync(readStream)).ToLowerInvariant();

                // Reject duplicate file content
                if (Directory.GetFiles(uploadsFolder, $"{hashHex}_*").Length > 0)
                {
                    return (false, $"Chứng từ '{file.FileName}' đã được nộp trước đó (trùng lặp nội dung file).");
                }

                var storedFileName = $"{hashHex}_{Path.GetFileName(file.FileName)}";
                var filePath = Path.Combine(uploadsFolder, storedFileName);

                readStream.Position = 0;
                await using (var fileStream = new FileStream(filePath, FileMode.Create))
                {
                    await readStream.CopyToAsync(fileStream);
                }

                receiptUrl ??= $"/uploads/receipts/{storedFileName}";
            }
        }

        var signedAmount = model.TransactionType.Equals("chi", StringComparison.OrdinalIgnoreCase)
            ? -Math.Abs(model.Amount)
            : Math.Abs(model.Amount);

        var fullDescription = string.IsNullOrWhiteSpace(model.Activity)
            ? model.Description
            : $"[{model.Activity}] {model.Description}";

        if (!string.IsNullOrWhiteSpace(model.MerchantName))
            fullDescription += $" • ĐV: {model.MerchantName}";

        var expense = new Expense
        {
            ProjectId = model.ProjectId > 0 ? model.ProjectId : 1,
            Amount = signedAmount,
            Currency = model.Currency,
            Description = fullDescription,
            DocumentType = model.TransactionType.Equals("thu", StringComparison.OrdinalIgnoreCase) ? "Phiếu thu" : "Hóa đơn / Chứng từ",
            ReceiptUrl = receiptUrl ?? "",
            Status = ExpenseStatus.Pending,
            CreatedDate = DateTime.UtcNow
        };

        _ctx.Expenses.Add(expense);
        var saved = await _ctx.SaveChangesAsync() > 0;
        return (saved, saved ? null : "Không thể lưu giao dịch vào cơ sở dữ liệu.");
    }

    public async Task<ExpenseItemViewModel?> GetExpenseDetailsAsync(int? id)
    {
        if (id == null) return null;

        var expense = await _ctx.Expenses
            .Include(e => e.Project)
            .FirstOrDefaultAsync(e => e.Id == id);

        if (expense == null) return null;

        return new ExpenseItemViewModel
        {
            Id = expense.Id,
            ProjectId = expense.ProjectId,
            ProjectName = expense.Project?.Name ?? "N/A",
            Amount = expense.Amount,
            Currency = expense.Currency,
            Description = expense.Description ?? string.Empty,
            Status = expense.Status,
            StatusLabel = expense.Status switch
            {
                ExpenseStatus.Pending => "Đang chờ",
                ExpenseStatus.NeedsMore => "Cần bổ sung",
                ExpenseStatus.Recorded => "Đã ghi",
                ExpenseStatus.Rejected => "Bị từ chối",
                _ => "Không xác định"
            },
            StatusColor = expense.Status switch
            {
                ExpenseStatus.Pending => "bg-orange-100 text-orange-800",
                ExpenseStatus.NeedsMore => "bg-orange-100 text-orange-800",
                ExpenseStatus.Recorded => "bg-green-100 text-green-800",
                ExpenseStatus.Rejected => "bg-red-100 text-red-800",
                _ => "bg-gray-100 text-gray-800"
            },
            CreatedDate = expense.CreatedDate,
            CreatedDateFormatted = expense.CreatedDate.ToString("dd/MM/yyyy")
        };
    }

    public async Task<(ExpenseEditViewModel vm, List<object> projects)?> GetExpenseForEditAsync(int? id, HashSet<int>? allowedProjectIds = null)
    {
        if (id == null) return null;

        var expense = await _ctx.Expenses.FirstOrDefaultAsync(e => e.Id == id);
        if (expense == null) return null;

        var projects = await GetProjectsForDropdownAsync(allowedProjectIds);

        var vm = new ExpenseEditViewModel
        {
            Id = expense.Id,
            ProjectId = expense.ProjectId,
            Amount = expense.Amount,
            Currency = expense.Currency,
            Description = expense.Description ?? string.Empty,
            Status = expense.Status,
            ProjectName = (await _ctx.Projects.FirstOrDefaultAsync(p => p.Id == expense.ProjectId))?.Name ?? string.Empty
        };

        return (vm, projects);
    }

    public async Task<bool> UpdateExpenseAsync(int id, ExpenseEditViewModel model)
    {
        var expense = await _ctx.Expenses.FirstOrDefaultAsync(e => e.Id == id);
        if (expense == null) return false;

        expense.ProjectId = model.ProjectId;
        expense.Amount = model.Amount;
        expense.Currency = model.Currency;
        expense.Description = model.Description;
        if (model.Status == ExpenseStatus.Recorded && expense.Status != ExpenseStatus.Recorded) expense.IsPublic = true;
        expense.Status = model.Status;

        await _ctx.SaveChangesAsync();

        return true;
    }

    public async Task<bool> DeleteExpenseAsync(int id)
    {
        var expense = await _ctx.Expenses.FirstOrDefaultAsync(e => e.Id == id);
        if (expense == null) return false;

        var redactedUrls = (await _ctx.EvidenceRedactions.AsNoTracking().Where(r => r.ExpenseId == id && r.RedactedUrls != null).Select(r => r.RedactedUrls!).ToListAsync())
            .SelectMany(s => s.Split('|', StringSplitOptions.RemoveEmptyEntries)).ToList();

        // 1w34: chứng từ hoàn tiền (/uploads/refunds/) và ảnh QR tài khoản (/uploads/refund-qr/) cũng phải được dọn.
        redactedUrls.AddRange((await _ctx.ExpenseRefunds.AsNoTracking().Where(r => r.ExpenseId == id).Select(r => r.ProofUrl).ToListAsync())
            .Where(u => !string.IsNullOrEmpty(u)));
        if (!string.IsNullOrEmpty(expense.RefundQrUrl)) redactedUrls.Add(expense.RefundQrUrl);
        // C3: file chứng từ gốc (EvidenceUrls, ReceiptUrl, hóa đơn, chuyển khoản): chỉ xóa file không còn hàng nào tham chiếu (file dùng chung theo SHA-256).
        var evidenceUrls = await UploadCleanup.EvidenceUrlsAsync(_ctx, e => e.Id == id);

        // Câu hỏi của nhà tài trợ tham chiếu giao dịch bằng NoAction nên phải xóa trước, nếu không bị lỗi khóa ngoại.
        _ctx.SponsorQuestions.RemoveRange(_ctx.SponsorQuestions.Where(q => q.ExpenseId == id));
        _ctx.Expenses.Remove(expense);
        await _ctx.SaveChangesAsync();
        UploadedFiles.DeleteUrls(_env.WebRootPath, redactedUrls);
        await UploadCleanup.DeleteUnreferencedAsync(_ctx, _env.WebRootPath, evidenceUrls);

        return true;
    }

    public async Task<ExpenseReviewViewModel?> GetExpenseForReviewAsync(int? id)
    {
        if (id == null) return null;

        var expense = await _ctx.Expenses
            .Include(e => e.Project)
            .FirstOrDefaultAsync(e => e.Id == id);

        if (expense == null) return null;

        return new ExpenseReviewViewModel
        {
            Id = expense.Id,
            ProjectName = expense.Project?.Name ?? "N/A",
            Amount = expense.Amount,
            Currency = expense.Currency,
            Description = expense.Description ?? string.Empty,
            Status = expense.Status,
            StatusLabel = expense.Status switch
            {
                ExpenseStatus.Pending => "Đang chờ",
                ExpenseStatus.NeedsMore => "Cần bổ sung",
                ExpenseStatus.Recorded => "Đã ghi",
                ExpenseStatus.Rejected => "Bị từ chối",
                _ => "Không xác định"
            },
            CreatedDateFormatted = expense.CreatedDate.ToString("dd/MM/yyyy"),
            NewStatus = expense.Status
        };
    }

    public async Task<bool> UpdateExpenseStatusAsync(int id, ExpenseReviewViewModel model)
    {
        var expense = await _ctx.Expenses.FirstOrDefaultAsync(e => e.Id == id);
        if (expense == null) return false;

        if (model.NewStatus == ExpenseStatus.Recorded && expense.Status != ExpenseStatus.Recorded) expense.IsPublic = true;
        expense.Status = model.NewStatus;
        await _ctx.SaveChangesAsync();

        return true;
    }
}