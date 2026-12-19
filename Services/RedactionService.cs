using Microsoft.EntityFrameworkCore;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Processing;
using Wigo.Data;
using Wigo.Helpers;
using Wigo.Models;
using Wigo.Models.Enums;
using Wigo.ViewModels;

namespace Wigo.Services;

public class RedactionService : IRedactionService
{
    private const int MaxPages = 30;
    private const long MaxFileBytes = 8 * 1024 * 1024;
    private const int MaxWidth = 2400;
    private const int MaxSourcePixels = 10000;

    private readonly WigoDbContext _ctx;
    private readonly IWebHostEnvironment _env;
    private readonly IWigoUiService _ui;

    public RedactionService(WigoDbContext ctx, IWebHostEnvironment env, IWigoUiService ui)
    {
        _ctx = ctx;
        _env = env;
        _ui = ui;
    }

    private static List<string> EvidenceUrlsOf(string? evidenceUrls, string? receiptUrl)
    {
        var urls = (evidenceUrls ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (urls.Count == 0 && !string.IsNullOrWhiteSpace(receiptUrl)) urls.Add(receiptUrl);
        return urls;
    }

    private static bool IsPdfUrl(string url) => url.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);

    private static int IndexOf(IReadOnlyList<string> urls, string sourceUrl)
    {
        for (var i = 0; i < urls.Count; i++)
            if (string.Equals(urls[i], sourceUrl, StringComparison.Ordinal)) return i;
        return -1;
    }

    public async Task<int> SyncProjectAsync(int projectId)
    {
        var sponsor = await HasActiveSponsorAsync(projectId);
        var expenses = await _ctx.Expenses.AsNoTracking()
            .Where(e => e.ProjectId == projectId && e.Status == ExpenseStatus.Recorded && (e.IsPublic || sponsor) && !e.NoEvidence)
            .Select(e => new { e.Id, e.EvidenceUrls, e.ReceiptUrl })
            .ToListAsync();
        if (expenses.Count == 0) return 0;
        var ids = expenses.Select(e => e.Id).ToList();
        var existing = (await _ctx.EvidenceRedactions.AsNoTracking()
            .Where(r => ids.Contains(r.ExpenseId))
            .Select(r => new { r.ExpenseId, r.SourceUrl })
            .ToListAsync())
            .Select(x => (x.ExpenseId, x.SourceUrl))
            .ToHashSet();
        var added = 0;
        foreach (var e in expenses)
            foreach (var url in EvidenceUrlsOf(e.EvidenceUrls, e.ReceiptUrl).Distinct())
            {
                if (!existing.Add((e.Id, url))) continue;
                _ctx.EvidenceRedactions.Add(new EvidenceRedaction
                {
                    ExpenseId = e.Id,
                    SourceUrl = url,
                    Status = RedactionStatus.Pending,
                    CreatedAt = DateTime.UtcNow,
                });
                added++;
            }
        if (added > 0) await _ctx.SaveChangesAsync();
        return added;
    }

    public async Task<List<RedactionRow>> ListAsync(int projectId)
    {
        var rows = await _ctx.EvidenceRedactions.AsNoTracking()
            .Where(r => r.Expense != null && r.Expense.ProjectId == projectId)
            .Select(r => new
            {
                r.Id,
                r.ExpenseId,
                r.SourceUrl,
                r.Status,
                r.PageCount,
                r.UpdatedByName,
                r.UpdatedAt,
                r.RedactedUrls,
                ExpenseCreated = r.Expense!.CreatedDate,
                ExpenseDescription = r.Expense!.Description,
                ExpenseAmount = r.Expense!.Amount,
                ExpenseIsPublic = r.Expense!.IsPublic,
                ExpenseEvidenceUrls = r.Expense!.EvidenceUrls,
                ExpenseReceiptUrl = r.Expense!.ReceiptUrl,
            })
            .ToListAsync();
        var mapped = rows.Select(x =>
        {
            var urls = EvidenceUrlsOf(x.ExpenseEvidenceUrls, x.ExpenseReceiptUrl);
            var index = IndexOf(urls, x.SourceUrl);
            var row = new RedactionRow(
                x.Id,
                x.ExpenseId,
                WigoExpense.ExpenseCode(x.ExpenseId),
                string.IsNullOrWhiteSpace(x.ExpenseDescription) ? "Giao dịch" : x.ExpenseDescription!,
                Math.Abs(x.ExpenseAmount),
                x.ExpenseAmount > 0,
                x.ExpenseIsPublic,
                index,
                x.SourceUrl,
                IsPdfUrl(x.SourceUrl),
                x.Status,
                x.PageCount,
                x.UpdatedByName,
                x.UpdatedAt,
                (x.RedactedUrls ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).Length);
            return (Row: row, x.ExpenseCreated, x.ExpenseId, SortIndex: index < 0 ? int.MaxValue : index);
        });
        return mapped.OrderByDescending(x => x.ExpenseCreated)
            .ThenByDescending(x => x.ExpenseId)
            .ThenBy(x => x.SortIndex)
            .Select(x => x.Row)
            .ToList();
    }

    public async Task<List<RedactionFileInfo>> ForExpenseAsync(int expenseId)
    {
        var rows = await _ctx.EvidenceRedactions.AsNoTracking()
            .Where(r => r.ExpenseId == expenseId)
            .Select(r => new { r.Id, r.SourceUrl, r.Status, r.RedactedUrls })
            .ToListAsync();
        return rows.Select(r => new RedactionFileInfo(r.Id, r.SourceUrl, r.Status,
            (r.RedactedUrls ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).Length)).ToList();
    }

    public async Task<EvidenceRedaction?> GetAsync(int redactionId) =>
        await _ctx.EvidenceRedactions.AsNoTracking().Include(r => r.Expense).FirstOrDefaultAsync(r => r.Id == redactionId);

    public async Task<(bool Ok, string? Error)> MarkNotNeededFromOriginalAsync(int redactionId)
    {
        var r = await _ctx.EvidenceRedactions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == redactionId);
        if (r == null) return (false, "Không tìm thấy chứng từ.");
        if (r.Status != RedactionStatus.Pending) return (false, "Dòng này không còn ở trạng thái Chờ che.");
        if (IsPdfUrl(r.SourceUrl)) return (false, "PDF cần mở từng dòng để tách trang.");
        var resolved = UploadedFiles.Resolve(_env.WebRootPath, r.SourceUrl);
        if (resolved == null) return (false, "Không đọc được file gốc.");
        var bytes = await File.ReadAllBytesAsync(resolved.Value.Path);
        await using var ms = new MemoryStream(bytes);
        var file = new FormFile(ms, 0, bytes.Length, "pages", Path.GetFileName(resolved.Value.Path));
        return await SaveRedactedAsync(redactionId, RedactionStatus.NotNeeded, new[] { file });
    }

    public async Task<(bool Ok, string? Error)> SaveRedactedAsync(int redactionId, RedactionStatus status, IReadOnlyList<IFormFile> pages)
    {
        if (status is not (RedactionStatus.Redacted or RedactionStatus.NotNeeded))
            return (false, "Trạng thái che không hợp lệ.");
        if (pages == null || pages.Count is < 1 or > MaxPages)
            return (false, $"Cần từ 1 đến {MaxPages} ảnh.");
        if (pages.Any(p => p.Length > MaxFileBytes))
            return (false, "Mỗi ảnh tối đa 8 MB.");

        var r = await _ctx.EvidenceRedactions.Include(x => x.Expense).FirstOrDefaultAsync(x => x.Id == redactionId);
        if (r == null) return (false, "Không tìm thấy chứng từ.");

        var folder = Path.Combine(_env.WebRootPath, "uploads", "redacted");
        Directory.CreateDirectory(folder);
        var writtenPaths = new List<string>();
        var writtenUrls = new List<string>();

        foreach (var page in pages)
        {
            ImageInfo? info;
            try
            {
                await using var probe = page.OpenReadStream();
                info = await Image.IdentifyAsync(probe);
            }
            catch (Exception)
            {
                DeletePaths(writtenPaths);
                return (false, "File không phải ảnh hợp lệ.");
            }
            if (info == null)
            {
                DeletePaths(writtenPaths);
                return (false, "File không phải ảnh hợp lệ.");
            }
            if (info.Width > MaxSourcePixels || info.Height > MaxSourcePixels)
            {
                DeletePaths(writtenPaths);
                return (false, $"Ảnh quá lớn (tối đa {MaxSourcePixels} px mỗi chiều).");
            }

            Image? image;
            try
            {
                await using var stream = page.OpenReadStream();
                image = await Image.LoadAsync(stream);
            }
            catch (Exception)
            {
                DeletePaths(writtenPaths);
                return (false, "File không phải ảnh hợp lệ.");
            }

            using (image)
            {
                image.Metadata.ExifProfile = null;
                image.Metadata.XmpProfile = null;
                image.Metadata.IccProfile = null;
                image.Metadata.IptcProfile = null;
                if (image.Width > MaxWidth)
                {
                    var height = (int)Math.Round(image.Height * (double)MaxWidth / image.Width);
                    image.Mutate(x => x.Resize(MaxWidth, Math.Max(1, height)));
                }
                var name = $"{Guid.NewGuid():N}.jpg";
                var path = Path.Combine(folder, name);
                try
                {
                    await using var output = new FileStream(path, FileMode.Create);
                    await image.SaveAsJpegAsync(output, new JpegEncoder { Quality = 85 });
                }
                catch (Exception)
                {
                    if (File.Exists(path)) File.Delete(path);
                    DeletePaths(writtenPaths);
                    return (false, "Không lưu được ảnh, vui lòng thử lại.");
                }
                writtenPaths.Add(path);
                writtenUrls.Add($"/uploads/redacted/{name}");
            }
        }

        var oldUrls = r.RedactedUrlList.ToList();
        r.RedactedUrls = string.Join('|', writtenUrls);
        r.PageCount = writtenUrls.Count;
        r.Status = status;
        var (actorName, actorId) = await _ui.GetActorInfoAsync();
        r.UpdatedByName = actorName;
        r.UpdatedByUserId = actorId;
        r.UpdatedAt = DateTime.UtcNow;
        await _ctx.SaveChangesAsync();
        foreach (var url in oldUrls) DeleteUrl(url);

        var action = status == RedactionStatus.Redacted ? "redacted" : "redaction_not_needed";
        await _ui.LogAsync(r.Expense?.ProjectId, r.ExpenseId, action, $"{Path.GetFileName(r.SourceUrl)} · {r.PageCount} trang");
        return (true, null);
    }

    public async Task<bool> SetNotPublicAsync(int redactionId)
    {
        var r = await _ctx.EvidenceRedactions.Include(x => x.Expense).FirstOrDefaultAsync(x => x.Id == redactionId);
        if (r == null) return false;
        var oldUrls = r.RedactedUrlList.ToList();
        r.Status = RedactionStatus.NotPublic;
        r.RedactedUrls = null;
        r.PageCount = 0;
        await SetUpdatedByAsync(r);
        await _ctx.SaveChangesAsync();
        foreach (var url in oldUrls) DeleteUrl(url);
        await _ui.LogAsync(r.Expense?.ProjectId, r.ExpenseId, "redaction_not_public", Path.GetFileName(r.SourceUrl));
        return true;
    }

    public async Task<bool> ResetAsync(int redactionId)
    {
        var r = await _ctx.EvidenceRedactions.Include(x => x.Expense).FirstOrDefaultAsync(x => x.Id == redactionId);
        if (r == null) return false;
        var oldUrls = r.RedactedUrlList.ToList();
        r.Status = RedactionStatus.Pending;
        r.RedactedUrls = null;
        r.PageCount = 0;
        await SetUpdatedByAsync(r);
        await _ctx.SaveChangesAsync();
        foreach (var url in oldUrls) DeleteUrl(url);
        await _ui.LogAsync(r.Expense?.ProjectId, r.ExpenseId, "redaction_reset", Path.GetFileName(r.SourceUrl));
        return true;
    }

    public async Task<List<EvidenceRedaction>> PublicImagesAsync(int expenseId)
    {
        var expense = await _ctx.Expenses.AsNoTracking().Where(e => e.Id == expenseId)
            .Select(e => new { e.EvidenceUrls, e.ReceiptUrl }).FirstOrDefaultAsync();
        var urls = EvidenceUrlsOf(expense?.EvidenceUrls, expense?.ReceiptUrl);
        var rows = await _ctx.EvidenceRedactions.AsNoTracking().Where(r => r.ExpenseId == expenseId).ToListAsync();
        return rows.Where(r => r.IsShownOnPortal)
            .OrderBy(r => { var i = IndexOf(urls, r.SourceUrl); return i < 0 ? int.MaxValue : i; })
            .ThenBy(r => r.Id)
            .ToList();
    }

    public async Task<bool> HasActiveSponsorAsync(int projectId) =>
        await _ctx.ProjectMembers.AsNoTracking().AnyAsync(m => m.ProjectId == projectId && m.Role == WigoRoles.Sponsor && m.Status == ProjectMember.StatusActive && m.UserId != null);

    public async Task<int> PendingCountAsync(int projectId)
    {
        var sponsor = await HasActiveSponsorAsync(projectId);
        return await _ctx.EvidenceRedactions.AsNoTracking()
            .CountAsync(r => r.Status == RedactionStatus.Pending && r.Expense != null
                && r.Expense.ProjectId == projectId && r.Expense.Status == ExpenseStatus.Recorded && (r.Expense.IsPublic || sponsor));
    }

    private async Task SetUpdatedByAsync(EvidenceRedaction r)
    {
        var (actorName, actorId) = await _ui.GetActorInfoAsync();
        r.UpdatedByName = actorName;
        r.UpdatedByUserId = actorId;
        r.UpdatedAt = DateTime.UtcNow;
    }

    private void DeleteUrl(string url)
    {
        var resolved = UploadedFiles.Resolve(_env.WebRootPath, url);
        if (resolved != null) DeletePaths(new[] { resolved.Value.Path });
    }

    private static void DeletePaths(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
