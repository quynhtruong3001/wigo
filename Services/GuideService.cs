using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Models.Enums;
using Wigo.ViewModels;

namespace Wigo.Services;

/// <summary>
/// 1w39: dữ liệu cho trang "Hướng dẫn" và tour tương tác (wwwroot/js/wigo-tour.js). Kịch bản tour là dữ liệu JS (wigo-tours.js);
/// service này chỉ cung cấp NGỮ CẢNH của người dùng: vai trò hệ thống, vai trò ở từng dự án và vài id mẫu để tour mở đúng trang thật.
/// Không sửa dữ liệu nào ngoài cờ <c>User.TourSeenAt</c>.
/// </summary>
public interface IGuideService
{
    Task<GuidePageVm> BuildAsync(ClaimsPrincipal user);
    /// <summary>true khi người dùng đã đăng nhập và chưa xem / bỏ qua tour chào mừng (<c>User.TourSeenAt == null</c>).</summary>
    Task<bool> NeedsWelcomeAsync(ClaimsPrincipal user);
    Task MarkSeenAsync(ClaimsPrincipal user);
}

public class GuideService : IGuideService
{
    private readonly WigoDbContext _ctx;
    private readonly IProjectAccessService _access;

    public GuideService(WigoDbContext ctx, IProjectAccessService access)
    {
        _ctx = ctx;
        _access = access;
    }

    private static string? UserId(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>manager | sponsor | member: chọn tour chào mừng phù hợp vai trò hệ thống.</summary>
    public static string WelcomeKind(ClaimsPrincipal user) =>
        user.IsInRole("FinanceLead") || user.IsInRole("Admin") || user.IsInRole("SuperAdmin") ? "manager"
        : user.IsInRole("Sponsor") && !user.IsInRole("Member") ? "sponsor"
        : "member";

    public async Task<GuidePageVm> BuildAsync(ClaimsPrincipal user)
    {
        var roles = await _access.RolesByProjectAsync(user);
        var ids = roles.Keys.ToList();
        var projects = await _ctx.Projects.AsNoTracking()
            .Where(p => ids.Contains(p.Id) && !p.IsArchived)
            .OrderBy(p => p.Id)
            .Select(p => new { p.Id, p.Name })
            .ToListAsync();
        ids = projects.Select(p => p.Id).ToList();

        // Giao dịch mẫu cho từng dự án: ưu tiên khoản đang chờ / cần bổ sung (tour duyệt), rồi bất kỳ khoản nào; khoản cần hoàn (tour hoàn tiền).
        var expenses = await _ctx.Expenses.AsNoTracking()
            .Where(e => ids.Contains(e.ProjectId))
            .Select(e => new { e.Id, e.ProjectId, e.Status, e.NeedsRefund })
            .ToListAsync();
        var now = DateTime.UtcNow;
        var links = await _ctx.ProjectSubmitLinks.AsNoTracking()
            .Where(l => ids.Contains(l.ProjectId) && l.RevokedAt == null && l.ExpiresAt > now && (l.MaxSubmissions == null || l.UseCount < l.MaxSubmissions))
            .OrderByDescending(l => l.CreatedAt)
            .Select(l => new { l.ProjectId, l.Token })
            .ToListAsync();

        var items = projects.Select(p =>
        {
            var role = roles[p.Id];
            var ex = expenses.Where(e => e.ProjectId == p.Id).OrderBy(e => e.Id).ToList();
            int? sample = ex.Where(e => e.Status == ExpenseStatus.Pending).Select(e => (int?)e.Id).FirstOrDefault()
                ?? ex.Where(e => e.Status == ExpenseStatus.NeedsMore).Select(e => (int?)e.Id).FirstOrDefault()
                ?? ex.Select(e => (int?)e.Id).FirstOrDefault();
            int? refund = ex.Where(e => e.NeedsRefund && e.Status == ExpenseStatus.Recorded).Select(e => (int?)e.Id).FirstOrDefault()
                ?? ex.Where(e => e.NeedsRefund).Select(e => (int?)e.Id).FirstOrDefault();
            var guest = WigoRoles.CanApprove(role) ? links.FirstOrDefault(l => l.ProjectId == p.Id)?.Token : null;
            return new GuideProjectVm { Id = p.Id, Name = p.Name, Role = role, ExpenseId = sample, RefundExpenseId = refund, GuestToken = guest };
        }).ToList();

        return new GuidePageVm
        {
            SystemRoles = new[] { "SuperAdmin", "Admin", "FinanceLead", "Member", "Sponsor" }.Where(user.IsInRole).ToList(),
            WelcomeTour = "welcome-" + WelcomeKind(user),
            Projects = items,
        };
    }

    public async Task<bool> NeedsWelcomeAsync(ClaimsPrincipal user)
    {
        var id = UserId(user);
        if (id == null || user.Identity?.IsAuthenticated != true) return false;
        return await _ctx.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.TourSeenAt == null).FirstOrDefaultAsync();
    }

    public async Task MarkSeenAsync(ClaimsPrincipal user)
    {
        var id = UserId(user);
        if (id == null) return;
        await _ctx.Users.Where(u => u.Id == id && u.TourSeenAt == null).ExecuteUpdateAsync(s => s.SetProperty(u => u.TourSeenAt, DateTime.UtcNow));
    }
}
