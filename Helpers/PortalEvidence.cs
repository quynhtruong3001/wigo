using Microsoft.AspNetCore.Mvc;
using Wigo.Services;
using Wigo.ViewModels;

namespace Wigo.Helpers;

/// <summary>
/// Dựng danh sách ảnh chứng từ đã che (1w31 đợt 2) cho trang giao dịch của cổng minh bạch và trang theo dõi.
/// Chỉ dùng URL từ <see cref="IRedactionService.PublicImagesAsync"/> (ảnh đã che), không bao giờ trả file gốc.
/// </summary>
public static class PortalEvidence
{
    public static async Task<List<PublicEvidenceItem>> BuildAsync(IRedactionService redactions, IUrlHelper url, string token, WigoExpensePageVm detail)
    {
        var items = new List<PublicEvidenceItem>();
        if (string.IsNullOrEmpty(token)) return items;
        var rows = await redactions.PublicImagesAsync(detail.Expense.Id);
        foreach (var row in rows)
        {
            var idx = -1;
            for (var i = 0; i < detail.Expense.EvidenceUrls.Count; i++)
                if (string.Equals(detail.Expense.EvidenceUrls[i], row.SourceUrl, StringComparison.Ordinal)) { idx = i; break; }
            var kind = idx >= 0 && idx < detail.Expense.Evidence.Count ? detail.Expense.Evidence[idx] : "invoice";
            var labelBase = kind == "transfer" ? "Ảnh chuyển khoản" : "Hóa đơn / biên nhận";
            for (var p = 0; p < row.RedactedUrlList.Count; p++)
                items.Add(new PublicEvidenceItem(
                    url.Action("EvidenceImage", "Portal", new { token, id = detail.Expense.Id, rid = row.Id, page = p })
                        ?? $"/p/{token}/e/{detail.Expense.Id}/img/{row.Id}/{p}",
                    labelBase + (row.PageCount > 1 ? $" · trang {p + 1}" : "")));
        }
        return items;
    }
}
