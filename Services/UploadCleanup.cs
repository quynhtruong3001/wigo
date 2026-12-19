using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Helpers;
using Wigo.Models;

namespace Wigo.Services;

/// <summary>
/// Dọn file chứng từ của giao dịch / dự án bị xóa (C3). File chứng từ đặt tên theo SHA-256 nên cùng nội dung dùng chung một file
/// giữa nhiều giao dịch: chỉ xóa file khi KHÔNG còn hàng nào khác tham chiếu. File ảnh demo (/uploads/demo/) dùng chung và được cài lại
/// mỗi lần khởi động, nên không bao giờ bị xóa (xem <see cref="UploadedFiles.DeleteUrls"/>).
/// </summary>
public static class UploadCleanup
{
    /// <summary>URL file chứng từ của các giao dịch thỏa điều kiện: EvidenceUrls, ReceiptUrl, FileUrl của hóa đơn và của ảnh chuyển khoản.</summary>
    public static async Task<List<string>> EvidenceUrlsAsync(WigoDbContext ctx, Expression<Func<Expense, bool>> pick)
    {
        var urls = new List<string>();
        foreach (var e in await ctx.Expenses.AsNoTracking().Where(pick).Select(e => new { e.EvidenceUrls, e.ReceiptUrl }).ToListAsync())
        {
            urls.AddRange((e.EvidenceUrls ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries));
            if (!string.IsNullOrEmpty(e.ReceiptUrl)) urls.Add(e.ReceiptUrl);
        }
        urls.AddRange(await ctx.Expenses.AsNoTracking().Where(pick).SelectMany(e => e.Invoices).Where(i => i.FileUrl != null).Select(i => i.FileUrl!).ToListAsync());
        urls.AddRange(await ctx.Expenses.AsNoTracking().Where(pick).SelectMany(e => e.Transfers).Select(t => t.FileUrl).ToListAsync());
        return urls.Where(u => !string.IsNullOrWhiteSpace(u)).Distinct().ToList();
    }

    /// <summary>Gọi SAU khi đã xóa hàng: xóa các file không còn được hàng nào tham chiếu (giao dịch khác, hóa đơn, chuyển khoản, bản che).</summary>
    public static async Task DeleteUnreferencedAsync(WigoDbContext ctx, string webRootPath, IEnumerable<string> urls)
    {
        var free = new List<string>();
        foreach (var url in urls.Distinct())
        {
            if (UploadedFiles.IsShared(url)) continue;
            var referenced = await ctx.Expenses.AnyAsync(e => e.ReceiptUrl == url || (e.EvidenceUrls != null && e.EvidenceUrls.Contains(url)))
                || await ctx.ExpenseInvoices.AnyAsync(i => i.FileUrl == url)
                || await ctx.ExpenseTransfers.AnyAsync(t => t.FileUrl == url)
                || await ctx.EvidenceRedactions.AnyAsync(r => r.SourceUrl == url);
            if (!referenced) free.Add(url);
        }
        UploadedFiles.DeleteUrls(webRootPath, free);
    }
}
