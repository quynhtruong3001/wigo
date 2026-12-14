using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Models;
using Wigo.ViewModels;

namespace Wigo.Services;

/// <summary>
/// Phân quyền truy cập theo dự án — available on every plan (Free, Pro, Business).
///   owner    → everything (settings, budget, sharing, access)
///   approver → view + approve / request more / reject
///   viewer   → read only
/// A project with no member rows behaves as before access control: every finance lead is its owner.
/// </summary>
public interface IProjectAccessService
{
    /// <summary>owner | approver | viewer | admin, or null when the user may not open the project.</summary>
    Task<string?> RoleAsync(ClaimsPrincipal user, int projectId);
    /// <summary>Project ids the user can open (null = all, for admins).</summary>
    Task<HashSet<int>?> VisibleProjectIdsAsync(ClaimsPrincipal user);
    Task<List<WigoMember>> MembersAsync(int projectId);
    Task<(bool Ok, string Message)> AddMemberAsync(int projectId, string email, string role, ClaimsPrincipal by);
    Task<(bool Ok, string Message)> ChangeRoleAsync(int projectId, int memberId, string role, ClaimsPrincipal by);
    Task<(bool Ok, string Message)> RemoveMemberAsync(int projectId, int memberId, ClaimsPrincipal by);
    /// <summary>Called when a lead creates a project: the creator becomes its owner.</summary>
    Task AddOwnerAsync(int projectId, ClaimsPrincipal creator);
}

public class ProjectAccessService : IProjectAccessService
{
    private static readonly string[] Roles = { WigoRoles.Owner, WigoRoles.Approver, WigoRoles.Viewer };
    private readonly WigoDbContext _ctx;

    public ProjectAccessService(WigoDbContext ctx) => _ctx = ctx;

    private static string? UserId(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier);

    private async Task<string?> EmailAsync(ClaimsPrincipal user)
    {
        var email = user.FindFirstValue(ClaimTypes.Email);
        if (!string.IsNullOrWhiteSpace(email)) return email.Trim().ToLowerInvariant();
        var id = UserId(user);
        if (id == null) return null;
        return (await _ctx.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.Email).FirstOrDefaultAsync())?.Trim().ToLowerInvariant();
    }

    private static bool IsLead(ClaimsPrincipal user) => user.IsInRole("FinanceLead") || user.IsInRole("Admin");

    public async Task<string?> RoleAsync(ClaimsPrincipal user, int projectId)
    {
        if (user.Identity?.IsAuthenticated != true) return null;
        if (user.IsInRole("Admin")) return "admin";
        var project = await _ctx.Projects.AsNoTracking().Where(p => p.Id == projectId).Select(p => new { p.CreatedByUserId }).FirstOrDefaultAsync();
        if (project == null) return null;
        var members = await _ctx.ProjectMembers.AsNoTracking().Where(m => m.ProjectId == projectId).ToListAsync();
        if (members.Count == 0) return IsLead(user) ? WigoRoles.Owner : null;
        var email = await EmailAsync(user);
        var mine = members.FirstOrDefault(m => m.Email == email);
        if (mine != null) return mine.Role;
        return project.CreatedByUserId != null && project.CreatedByUserId == UserId(user) ? WigoRoles.Owner : null;
    }

    public async Task<HashSet<int>?> VisibleProjectIdsAsync(ClaimsPrincipal user)
    {
        if (user.IsInRole("Admin")) return null;
        if (user.Identity?.IsAuthenticated != true) return new HashSet<int>();
        var email = await EmailAsync(user);
        var id = UserId(user);
        var lead = IsLead(user);
        var rows = await _ctx.Projects.AsNoTracking()
            .Select(p => new { p.Id, p.CreatedByUserId, Count = p.Members.Count, Mine = p.Members.Any(m => m.Email == email) })
            .ToListAsync();
        return rows.Where(r => r.Mine || (r.Count == 0 && lead) || (id != null && r.CreatedByUserId == id)).Select(r => r.Id).ToHashSet();
    }

    public async Task<List<WigoMember>> MembersAsync(int projectId) =>
        await _ctx.ProjectMembers.AsNoTracking().Where(m => m.ProjectId == projectId)
            .OrderBy(m => m.Role == WigoRoles.Owner ? 0 : m.Role == WigoRoles.Approver ? 1 : 2).ThenBy(m => m.Email)
            .Select(m => new WigoMember { Id = m.Id, Email = m.Email, DisplayName = m.DisplayName, Role = m.Role })
            .ToListAsync();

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
        var email = await EmailAsync(creator);
        if (email == null || await _ctx.ProjectMembers.AnyAsync(m => m.ProjectId == projectId && m.Email == email)) return;
        _ctx.ProjectMembers.Add(new ProjectMember { ProjectId = projectId, Email = email, DisplayName = await ActorNameAsync(creator), Role = WigoRoles.Owner, CreatedAt = DateTime.UtcNow, AddedBy = "Tự động khi tạo dự án" });
        await _ctx.SaveChangesAsync();
    }

    public async Task<(bool Ok, string Message)> AddMemberAsync(int projectId, string email, string role, ClaimsPrincipal by)
    {
        email = (email ?? string.Empty).Trim().ToLowerInvariant();
        if (!System.Net.Mail.MailAddress.TryCreate(email, out _)) return (false, "Email không hợp lệ.");
        if (!Roles.Contains(role)) return (false, "Vai trò không hợp lệ.");
        if (!await _ctx.Projects.AnyAsync(p => p.Id == projectId)) return (false, "Dự án không tồn tại.");
        if (await _ctx.ProjectMembers.AnyAsync(m => m.ProjectId == projectId && m.Email == email)) return (false, "Email này đã có quyền trong dự án.");

        var actor = await ActorNameAsync(by);
        // First grant on an open project: lock it to the current lead as owner so they keep access.
        if (!await _ctx.ProjectMembers.AnyAsync(m => m.ProjectId == projectId))
        {
            var me = await EmailAsync(by);
            if (me != null && me != email)
                _ctx.ProjectMembers.Add(new ProjectMember { ProjectId = projectId, Email = me, DisplayName = actor, Role = WigoRoles.Owner, CreatedAt = DateTime.UtcNow, AddedBy = actor });
        }

        var displayName = await _ctx.Users.AsNoTracking().Where(u => u.NormalizedEmail == email.ToUpperInvariant()).Select(u => u.FullName).FirstOrDefaultAsync();
        _ctx.ProjectMembers.Add(new ProjectMember { ProjectId = projectId, Email = email, DisplayName = displayName, Role = role, CreatedAt = DateTime.UtcNow, AddedBy = actor });
        Log(projectId, "access_granted", actor, UserId(by), $"{email} · {WigoRoles.Label(role)}");
        await _ctx.SaveChangesAsync();
        return (true, $"Đã cấp quyền {WigoRoles.Label(role)} cho {email}.");
    }

    public async Task<(bool Ok, string Message)> ChangeRoleAsync(int projectId, int memberId, string role, ClaimsPrincipal by)
    {
        if (!Roles.Contains(role)) return (false, "Vai trò không hợp lệ.");
        var m = await _ctx.ProjectMembers.FirstOrDefaultAsync(x => x.Id == memberId && x.ProjectId == projectId);
        if (m == null) return (false, "Không tìm thấy thành viên.");
        if (m.Role == WigoRoles.Owner && role != WigoRoles.Owner && !await _ctx.ProjectMembers.AnyAsync(x => x.ProjectId == projectId && x.Id != memberId && x.Role == WigoRoles.Owner))
            return (false, "Dự án cần ít nhất một Trưởng dự án.");
        var old = m.Role;
        m.Role = role;
        Log(projectId, "access_changed", await ActorNameAsync(by), UserId(by), $"{m.Email}: {WigoRoles.Label(old)} → {WigoRoles.Label(role)}");
        await _ctx.SaveChangesAsync();
        return (true, $"{m.Email} giờ là {WigoRoles.Label(role)}.");
    }

    public async Task<(bool Ok, string Message)> RemoveMemberAsync(int projectId, int memberId, ClaimsPrincipal by)
    {
        var m = await _ctx.ProjectMembers.FirstOrDefaultAsync(x => x.Id == memberId && x.ProjectId == projectId);
        if (m == null) return (false, "Không tìm thấy thành viên.");
        if (m.Role == WigoRoles.Owner && !await _ctx.ProjectMembers.AnyAsync(x => x.ProjectId == projectId && x.Id != memberId && x.Role == WigoRoles.Owner))
            return (false, "Không thể xóa Trưởng dự án cuối cùng.");
        _ctx.ProjectMembers.Remove(m);
        Log(projectId, "access_removed", await ActorNameAsync(by), UserId(by), $"{m.Email} ({WigoRoles.Label(m.Role)})");
        await _ctx.SaveChangesAsync();
        return (true, $"Đã thu hồi quyền của {m.Email}.");
    }
}
