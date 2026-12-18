using System.Text.RegularExpressions;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Models;
using Wigo.ViewModels;

namespace Wigo.Services;

/// <summary>
/// Phân quyền truy cập theo dự án — available on every plan (Free, Pro, Business).
///   owner     → everything (settings, budget, sharing, access)
///   approver  → view + approve / request more / reject
///   viewer    → read only
///   submitter → chỉ nộp chứng từ (không thấy trang nội bộ)
///   sponsor   → chỉ báo cáo nhà tài trợ + cổng công khai
/// Quyền chỉ đến từ dòng ProjectMembers (khớp UserId hoặc Email) — hoặc người tạo dự án là FinanceLead; vai trò hệ thống KHÔNG tự cho quyền vào dự án.
/// owner / approver / viewer chỉ có hiệu lực với tài khoản FinanceLead / Admin / SuperAdmin (tài khoản đăng nhập bằng số điện thoại không bao giờ có quyền quản lý).
/// Admin / SuperAdmin xem được mọi dự án.
/// </summary>
public interface IProjectAccessService
{
    /// <summary>owner | approver | viewer | submitter | sponsor | admin, or null when the user has no role in the project. Dùng <see cref="WigoRoles.CanView"/> / CanSubmit để biết được làm gì.</summary>
    Task<string?> RoleAsync(ClaimsPrincipal user, int projectId);
    /// <summary>Dự án người dùng được xem trang nội bộ (owner / approver / viewer). null = tất cả (admin).</summary>
    Task<HashSet<int>?> VisibleProjectIdsAsync(ClaimsPrincipal user);
    /// <summary>Dự án người dùng được nộp chứng từ vào (submitter trở lên). null = tất cả (admin).</summary>
    Task<HashSet<int>?> SubmittableProjectIdsAsync(ClaimsPrincipal user);
    /// <summary>Dự án người dùng được duyệt giao dịch (owner / approver). null = tất cả (admin).</summary>
    Task<HashSet<int>?> ApprovableProjectIdsAsync(ClaimsPrincipal user);
    /// <summary>Dự án người dùng có vai trò Nhà tài trợ.</summary>
    Task<HashSet<int>> SponsorProjectIdsAsync(ClaimsPrincipal user);
    Task<List<WigoMember>> MembersAsync(int projectId);
    /// <summary>identifier = email hoặc số điện thoại Việt Nam.</summary>
    Task<(bool Ok, string Message)> AddMemberAsync(int projectId, string identifier, string role, ClaimsPrincipal by);
    Task<(bool Ok, string Message)> ChangeRoleAsync(int projectId, int memberId, string role, ClaimsPrincipal by);
    Task<(bool Ok, string Message)> RemoveMemberAsync(int projectId, int memberId, ClaimsPrincipal by);
    /// <summary>Called when a lead creates a project: the creator becomes its owner.</summary>
    Task AddOwnerAsync(int projectId, ClaimsPrincipal creator);
}

public class ProjectAccessService : IProjectAccessService
{
    private readonly WigoDbContext _ctx;

    public ProjectAccessService(WigoDbContext ctx) => _ctx = ctx;

    private static string? UserId(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier);

    private async Task<string?> EmailAsync(ClaimsPrincipal user)
    {
        var email = user.FindFirstValue(ClaimTypes.Email);
        if (!string.IsNullOrWhiteSpace(email)) return email.Trim().ToLowerInvariant();
        var id = UserId(user);
        if (id == null) return null;
        var fromDb = (await _ctx.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.Email).FirstOrDefaultAsync())?.Trim().ToLowerInvariant();
        return string.IsNullOrEmpty(fromDb) ? null : fromDb;
    }

    private static bool IsAdmin(ClaimsPrincipal user) => user.IsInRole("Admin") || user.IsInRole("SuperAdmin");
    private static bool HasManagementRights(ClaimsPrincipal user) => IsAdmin(user) || user.IsInRole("FinanceLead");

    /// <summary>"0768 738 714", "+84 768-738-714", "768738714" → "0768738714"; null nếu không phải số di động Việt Nam.</summary>
    public static string? NormalizePhone(string? input)
    {
        var digits = Regex.Replace(input ?? string.Empty, @"\D", "");
        if (digits.StartsWith("84") && digits.Length == 11) digits = "0" + digits[2..];
        else if (digits.Length == 9) digits = "0" + digits;
        return Regex.IsMatch(digits, @"^0(3|5|7|8|9)\d{8}$") ? digits : null;
    }

    /// <summary>
    /// Vai trò hiệu lực của người dùng ở từng dự án (không tính admin): dòng khớp UserId hoặc Email, vai trò cao nhất thắng.
    /// owner / approver / viewer chỉ tính khi tài khoản có quyền quản lý hệ thống (FinanceLead / Admin / SuperAdmin), kể cả khi dòng được cấp trước theo email.
    /// Người tạo dự án (FinanceLead) vẫn là owner nếu dự án chưa có dòng nào cho họ.
    /// </summary>
    private async Task<Dictionary<int, string>> EffectiveRolesAsync(ClaimsPrincipal user, int? onlyProject = null)
    {
        var result = new Dictionary<int, string>();
        if (user.Identity?.IsAuthenticated != true) return result;
        var id = UserId(user);
        var email = await EmailAsync(user);
        if (id == null && email == null) return result;
        var management = HasManagementRights(user);

        var rows = await _ctx.ProjectMembers.Where(m => (onlyProject == null || m.ProjectId == onlyProject)
                && ((id != null && m.UserId == id) || (email != null && m.Email == email)))
            .Select(m => new { m.Id, m.ProjectId, m.Role, m.UserId }).ToListAsync();

        foreach (var g in rows.GroupBy(r => r.ProjectId))
        {
            var best = g.Select(r => r.Role)
                .Where(r => WigoRoles.All.Contains(r) && (!WigoRoles.IsManagement(r) || management))
                .OrderBy(r => Array.IndexOf(WigoRoles.All, r)).FirstOrDefault();
            if (best != null) result[g.Key] = best;
        }

        // Gắn lười dòng cấp trước theo email với tài khoản (chỉ khi dự án chưa có dòng nào khác của chính tài khoản này).
        if (id != null)
        {
            var toLink = rows.Where(r => r.UserId == null).Select(r => r.Id).ToList();
            if (toLink.Count > 0)
                await _ctx.ProjectMembers.Where(m => toLink.Contains(m.Id) && m.UserId == null
                        && !_ctx.ProjectMembers.Any(o => o.ProjectId == m.ProjectId && o.UserId == id))
                    .ExecuteUpdateAsync(x => x.SetProperty(m => m.UserId, id));
        }

        if (management && id != null)
        {
            var created = await _ctx.Projects.AsNoTracking().Where(p => p.CreatedByUserId == id && (onlyProject == null || p.Id == onlyProject)).Select(p => p.Id).ToListAsync();
            foreach (var pid in created) if (!result.ContainsKey(pid) && !rows.Any(r => r.ProjectId == pid)) result[pid] = WigoRoles.Owner;
        }
        return result;
    }

    public async Task<string?> RoleAsync(ClaimsPrincipal user, int projectId)
    {
        if (user.Identity?.IsAuthenticated != true) return null;
        if (IsAdmin(user)) return await _ctx.Projects.AsNoTracking().AnyAsync(p => p.Id == projectId) ? "admin" : null;
        var roles = await EffectiveRolesAsync(user, projectId);
        return roles.TryGetValue(projectId, out var role) ? role : null;
    }

    private async Task<HashSet<int>?> ProjectsWhereAsync(ClaimsPrincipal user, Func<string, bool> pick)
    {
        if (IsAdmin(user)) return null;
        var roles = await EffectiveRolesAsync(user);
        return roles.Where(kv => pick(kv.Value)).Select(kv => kv.Key).ToHashSet();
    }

    public Task<HashSet<int>?> VisibleProjectIdsAsync(ClaimsPrincipal user) => ProjectsWhereAsync(user, r => WigoRoles.CanView(r));
    public Task<HashSet<int>?> SubmittableProjectIdsAsync(ClaimsPrincipal user) => ProjectsWhereAsync(user, r => WigoRoles.CanSubmit(r));
    public Task<HashSet<int>?> ApprovableProjectIdsAsync(ClaimsPrincipal user) => ProjectsWhereAsync(user, r => WigoRoles.CanApprove(r));
    public async Task<HashSet<int>> SponsorProjectIdsAsync(ClaimsPrincipal user) =>
        (await EffectiveRolesAsync(user)).Where(kv => kv.Value == WigoRoles.Sponsor).Select(kv => kv.Key).ToHashSet();

    /// <summary>Vai trò hệ thống của các tài khoản (userId → tên vai trò).</summary>
    private async Task<Dictionary<string, List<string>>> SystemRolesAsync(IEnumerable<string> userIds)
    {
        var ids = userIds.Distinct().ToList();
        var rows = await (from ur in _ctx.UserRoles join r in _ctx.Roles on ur.RoleId equals r.Id where ids.Contains(ur.UserId) select new { ur.UserId, r.Name }).ToListAsync();
        return rows.GroupBy(x => x.UserId).ToDictionary(g => g.Key, g => g.Select(x => x.Name!).ToList());
    }

    public async Task<List<WigoMember>> MembersAsync(int projectId)
    {
        var rows = await _ctx.ProjectMembers.AsNoTracking().Where(m => m.ProjectId == projectId).ToListAsync();
        var emails = rows.Where(r => r.UserId == null && r.Email != null).Select(r => r.Email!.ToUpper()).ToList();
        var ids = rows.Where(r => r.UserId != null).Select(r => r.UserId!).ToList();
        var users = await _ctx.Users.AsNoTracking().Where(u => ids.Contains(u.Id) || (u.NormalizedEmail != null && emails.Contains(u.NormalizedEmail)))
            .Select(u => new { u.Id, u.Email, u.NormalizedEmail, u.PhoneNumber, u.FullName }).ToListAsync();
        var sys = await SystemRolesAsync(users.Select(u => u.Id));
        var list = rows.Select(m =>
        {
            var u = users.FirstOrDefault(x => x.Id == m.UserId) ?? (m.UserId == null && m.Email != null ? users.FirstOrDefault(x => x.NormalizedEmail == m.Email.ToUpperInvariant()) : null);
            return new WigoMember
            {
                Id = m.Id, Email = m.Email ?? (string.IsNullOrWhiteSpace(u?.Email) ? null : u!.Email!.ToLowerInvariant()), Phone = u?.PhoneNumber,
                DisplayName = m.DisplayName ?? u?.FullName, Role = m.Role, HasAccount = u != null,
                AllowedRoles = u == null ? WigoRoles.All.ToList() : WigoRoles.AllowedFor(sys.GetValueOrDefault(u.Id) ?? new()).ToList(),
            };
        }).ToList();
        return list.OrderBy(m => Array.IndexOf(WigoRoles.All, m.Role) is var i && i < 0 ? 99 : i).ThenBy(m => m.Contact).ToList();
    }

    private async Task<string> ActorNameAsync(ClaimsPrincipal by)
    {
        var id = UserId(by);
        var name = id == null ? null : await _ctx.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.FullName ?? u.Email).FirstOrDefaultAsync();
        return name ?? by.Identity?.Name ?? "Người phụ trách";
    }

    private void Log(int projectId, string action, string actor, string? actorId, string detail) =>
        _ctx.AuditLogs.Add(new AuditLog { ProjectId = projectId, Action = action, ActorName = actor, ActorUserId = actorId, ActorRole = "lead", Detail = detail, CreatedAt = DateTime.UtcNow });

    public async Task AddOwnerAsync(int projectId, ClaimsPrincipal creator)
    {
        var id = UserId(creator);
        var email = await EmailAsync(creator);
        if (id == null && email == null) return;
        if (await _ctx.ProjectMembers.AnyAsync(m => m.ProjectId == projectId && ((id != null && m.UserId == id) || (email != null && m.Email == email)))) return;
        _ctx.ProjectMembers.Add(new ProjectMember { ProjectId = projectId, UserId = id, Email = email, DisplayName = await ActorNameAsync(creator), Role = WigoRoles.Owner, CreatedAt = DateTime.UtcNow, AddedBy = "Tự động khi tạo dự án" });
        await _ctx.SaveChangesAsync();
    }

    private async Task<User?> FindByPhoneAsync(string phone)
    {
        var exact = await _ctx.Users.FirstOrDefaultAsync(u => u.PhoneNumber == phone || u.UserName == phone);
        if (exact != null) return exact;
        // tài khoản tạo sớm có thể lưu "0768 738 714" hoặc "+84…"
        var candidates = await _ctx.Users.AsNoTracking().Where(u => u.PhoneNumber != null).Select(u => new { u.Id, u.PhoneNumber }).ToListAsync();
        var match = candidates.FirstOrDefault(c => NormalizePhone(c.PhoneNumber) == phone);
        return match == null ? null : await _ctx.Users.FirstOrDefaultAsync(u => u.Id == match.Id);
    }

    private static string DeniedRoleMessage(string role, string[] allowed) =>
        WigoRoles.IsManagement(role)
            ? $"Tài khoản này chỉ có vai trò hệ thống thấp (đăng nhập bằng số điện thoại / Thành viên) nên không được cấp quyền {WigoRoles.Label(role)}. Chỉ cấp được: {string.Join(", ", allowed.Select(WigoRoles.Label))}. Muốn cấp quyền quản lý, người này cần tài khoản Trưởng tài chính hoặc Quản trị viên."
            : $"Tài khoản này không được cấp quyền {WigoRoles.Label(role)}. Chỉ cấp được: {string.Join(", ", allowed.Select(WigoRoles.Label))}.";

    public async Task<(bool Ok, string Message)> AddMemberAsync(int projectId, string identifier, string role, ClaimsPrincipal by)
    {
        identifier = (identifier ?? string.Empty).Trim();
        if (!WigoRoles.All.Contains(role)) return (false, "Vai trò không hợp lệ.");
        if (!await _ctx.Projects.AnyAsync(p => p.Id == projectId)) return (false, "Dự án không tồn tại.");

        User? account;
        string? email = null;
        string? phone = null;
        if (identifier.Contains('@'))
        {
            email = identifier.ToLowerInvariant();
            if (!System.Net.Mail.MailAddress.TryCreate(email, out _)) return (false, "Email không hợp lệ.");
            account = await _ctx.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == email.ToUpper());
        }
        else
        {
            phone = NormalizePhone(identifier);
            if (phone == null) return (false, "Nhập email hoặc số điện thoại di động hợp lệ (ví dụ 0768 738 714).");
            account = await FindByPhoneAsync(phone);
            if (account == null) return (false, "Chưa có tài khoản với SĐT này. Người này cần đăng ký trước (link mời sẽ có ở đợt sau).");
        }

        if (account != null)
        {
            var allowed = WigoRoles.AllowedFor((await SystemRolesAsync(new[] { account.Id })).GetValueOrDefault(account.Id) ?? new());
            if (!allowed.Contains(role)) return (false, DeniedRoleMessage(role, allowed));
            if (!string.IsNullOrWhiteSpace(account.Email)) email = account.Email.Trim().ToLowerInvariant();
        }

        var contact = email ?? phone!;
        if (await _ctx.ProjectMembers.AnyAsync(m => m.ProjectId == projectId && ((account != null && m.UserId == account.Id) || (email != null && m.Email == email))))
            return (false, "Người này đã có vai trò trong dự án.");

        var actor = await ActorNameAsync(by);
        // First grant on a project without any row: lock it to the current lead as owner so they keep access.
        if (!await _ctx.ProjectMembers.AnyAsync(m => m.ProjectId == projectId))
        {
            var myId = UserId(by);
            var me = await EmailAsync(by);
            if ((myId != null || me != null) && myId != account?.Id && me != email)
                _ctx.ProjectMembers.Add(new ProjectMember { ProjectId = projectId, UserId = myId, Email = me, DisplayName = actor, Role = WigoRoles.Owner, CreatedAt = DateTime.UtcNow, AddedBy = actor });
        }

        _ctx.ProjectMembers.Add(new ProjectMember { ProjectId = projectId, UserId = account?.Id, Email = email, DisplayName = account?.FullName, Role = role, CreatedAt = DateTime.UtcNow, AddedBy = actor });
        Log(projectId, "access_granted", actor, UserId(by), $"{contact} · {WigoRoles.Label(role)}{(account == null ? " (chưa có tài khoản)" : "")}");
        await _ctx.SaveChangesAsync();
        return (true, account == null
            ? $"Đã cấp trước quyền {WigoRoles.Label(role)} cho {contact}: có hiệu lực khi người này đăng ký bằng đúng email."
            : $"Đã cấp quyền {WigoRoles.Label(role)} cho {contact}.");
    }

    public async Task<(bool Ok, string Message)> ChangeRoleAsync(int projectId, int memberId, string role, ClaimsPrincipal by)
    {
        if (!WigoRoles.All.Contains(role)) return (false, "Vai trò không hợp lệ.");
        var m = await _ctx.ProjectMembers.FirstOrDefaultAsync(x => x.Id == memberId && x.ProjectId == projectId);
        if (m == null) return (false, "Không tìm thấy thành viên.");
        var account = m.UserId != null ? await _ctx.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == m.UserId)
            : m.Email != null ? await _ctx.Users.AsNoTracking().FirstOrDefaultAsync(u => u.NormalizedEmail == m.Email.ToUpper()) : null;
        if (account != null)
        {
            var allowed = WigoRoles.AllowedFor((await SystemRolesAsync(new[] { account.Id })).GetValueOrDefault(account.Id) ?? new());
            if (!allowed.Contains(role)) return (false, DeniedRoleMessage(role, allowed));
        }
        if (m.Role == WigoRoles.Owner && role != WigoRoles.Owner && !await _ctx.ProjectMembers.AnyAsync(x => x.ProjectId == projectId && x.Id != memberId && x.Role == WigoRoles.Owner))
            return (false, "Dự án cần ít nhất một Trưởng dự án.");
        var old = m.Role;
        var contact = m.Email ?? account?.PhoneNumber ?? "thành viên";
        m.Role = role;
        Log(projectId, "access_changed", await ActorNameAsync(by), UserId(by), $"{contact}: {WigoRoles.Label(old)} → {WigoRoles.Label(role)}");
        await _ctx.SaveChangesAsync();
        return (true, $"{contact} giờ là {WigoRoles.Label(role)}.");
    }

    public async Task<(bool Ok, string Message)> RemoveMemberAsync(int projectId, int memberId, ClaimsPrincipal by)
    {
        var m = await _ctx.ProjectMembers.FirstOrDefaultAsync(x => x.Id == memberId && x.ProjectId == projectId);
        if (m == null) return (false, "Không tìm thấy thành viên.");
        if (m.Role == WigoRoles.Owner && !await _ctx.ProjectMembers.AnyAsync(x => x.ProjectId == projectId && x.Id != memberId && x.Role == WigoRoles.Owner))
            return (false, "Không thể xóa Trưởng dự án cuối cùng.");
        var contact = m.Email ?? (m.UserId == null ? null : await _ctx.Users.AsNoTracking().Where(u => u.Id == m.UserId).Select(u => u.PhoneNumber).FirstOrDefaultAsync()) ?? "thành viên";
        _ctx.ProjectMembers.Remove(m);
        Log(projectId, "access_removed", await ActorNameAsync(by), UserId(by), $"{contact} ({WigoRoles.Label(m.Role)})");
        await _ctx.SaveChangesAsync();
        return (true, $"Đã thu hồi quyền của {contact}.");
    }
}
