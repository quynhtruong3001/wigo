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
/// Quyền chỉ đến từ dòng ProjectMembers đang active (khớp UserId; từ đợt D không còn khớp theo email) — hoặc người tạo dự án là FinanceLead; vai trò hệ thống KHÔNG tự cho quyền vào dự án.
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
    /// <summary>1w39 (trang Hướng dẫn): vai trò hiệu lực của người dùng ở TỪNG dự án (projectId → vai trò). Admin / SuperAdmin: mọi dự án với vai trò "admin".</summary>
    Task<Dictionary<int, string>> RolesByProjectAsync(ClaimsPrincipal user);
    Task<List<WigoMember>> MembersAsync(int projectId);
    /// <summary>Vai trò dự án được phép cấp cho một tài khoản theo vai trò hệ thống của họ.</summary>
    Task<string[]> AllowedRolesForAsync(string userId);
    /// <summary>
    /// true khi tài khoản đang bị vô hiệu hóa trong dự án. Dùng để (1) chặn duyệt giao dịch của người nộp bị vô hiệu hóa (ExpensesController.Decide),
    /// (2) chặn gửi yêu cầu tham gia. 1w30 (hoàn tiền) dùng lại hàm này để giữ khoản hoàn của người nộp bị vô hiệu hóa.
    /// </summary>
    Task<bool> IsSubmitterDisabledAsync(int projectId, string? userId);
    /// <summary>Vô hiệu hóa một thành viên (owner / admin). reason = fraud | left | other (other bắt buộc có ghi chú).</summary>
    Task<(bool Ok, string Message)> DisableMemberAsync(int projectId, int memberId, string reason, string? note, ClaimsPrincipal by);
    Task<(bool Ok, string Message)> EnableMemberAsync(int projectId, int memberId, ClaimsPrincipal by);
    /// <summary>Tạo dòng thành viên từ yêu cầu được duyệt (không kiểm quyền người gọi: nơi gọi đã kiểm). Trả lỗi nếu đã có dòng cho tài khoản này.</summary>
    Task<(bool Ok, string Message)> GrantMembershipAsync(int projectId, string userId, string role, string addedBy);
    /// <summary>identifier = email hoặc số điện thoại Việt Nam; người này phải đã có tài khoản (không cấp trước nữa).</summary>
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
    /// Vai trò hiệu lực của người dùng ở từng dự án (không tính admin): dòng active khớp UserId, vai trò cao nhất thắng; dòng bị vô hiệu hóa không cho vai trò nào.
    /// owner / approver / viewer chỉ tính khi tài khoản có quyền quản lý hệ thống (FinanceLead / Admin / SuperAdmin).
    /// Người tạo dự án (FinanceLead) vẫn là owner nếu dự án chưa có dòng nào cho họ.
    /// </summary>
    private async Task<Dictionary<int, string>> EffectiveRolesAsync(ClaimsPrincipal user, int? onlyProject = null)
    {
        var result = new Dictionary<int, string>();
        if (user.Identity?.IsAuthenticated != true) return result;
        var id = UserId(user);
        if (id == null) return result;
        var management = HasManagementRights(user);

        var rows = await _ctx.ProjectMembers.Where(m => (onlyProject == null || m.ProjectId == onlyProject) && m.UserId == id)
            .Select(m => new { m.Id, m.ProjectId, m.Role, m.Status }).ToListAsync();

        foreach (var g in rows.GroupBy(r => r.ProjectId))
        {
            var best = g.Where(r => r.Status == ProjectMember.StatusActive).Select(r => r.Role)
                .Where(r => WigoRoles.All.Contains(r) && (!WigoRoles.IsManagement(r) || management))
                .OrderBy(r => Array.IndexOf(WigoRoles.All, r)).FirstOrDefault();
            if (best != null) result[g.Key] = best;
        }

        if (management)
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

    public async Task<Dictionary<int, string>> RolesByProjectAsync(ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true) return new();
        if (IsAdmin(user)) return (await _ctx.Projects.AsNoTracking().Select(p => p.Id).ToListAsync()).ToDictionary(id => id, _ => "admin");
        return await EffectiveRolesAsync(user);
    }

    /// <summary>Vai trò hệ thống của các tài khoản (userId → tên vai trò).</summary>
    private async Task<Dictionary<string, List<string>>> SystemRolesAsync(IEnumerable<string> userIds)
    {
        var ids = userIds.Distinct().ToList();
        var rows = await (from ur in _ctx.UserRoles join r in _ctx.Roles on ur.RoleId equals r.Id where ids.Contains(ur.UserId) select new { ur.UserId, r.Name }).ToListAsync();
        return rows.GroupBy(x => x.UserId).ToDictionary(g => g.Key, g => g.Select(x => x.Name!).ToList());
    }

    public async Task<string[]> AllowedRolesForAsync(string userId) =>
        WigoRoles.AllowedFor((await SystemRolesAsync(new[] { userId })).GetValueOrDefault(userId) ?? new());

    public async Task<List<WigoMember>> MembersAsync(int projectId)
    {
        var rows = await _ctx.ProjectMembers.AsNoTracking().Where(m => m.ProjectId == projectId).ToListAsync();
        var ids = rows.Where(r => r.UserId != null).Select(r => r.UserId!).ToList();
        var users = await _ctx.Users.AsNoTracking().Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.Email, u.PhoneNumber, u.FullName }).ToListAsync();
        var sys = await SystemRolesAsync(users.Select(u => u.Id));
        var list = rows.Select(m =>
        {
            var u = m.UserId == null ? null : users.FirstOrDefault(x => x.Id == m.UserId);
            return new WigoMember
            {
                Id = m.Id, UserId = m.UserId, Email = m.Email ?? (string.IsNullOrWhiteSpace(u?.Email) ? null : u!.Email!.ToLowerInvariant()), Phone = u?.PhoneNumber,
                DisplayName = m.DisplayName ?? u?.FullName, Role = m.Role, HasAccount = u != null, IsLegacy = m.UserId == null,
                AllowedRoles = u == null ? new() : WigoRoles.AllowedFor(sys.GetValueOrDefault(u.Id) ?? new()).ToList(),
                IsDisabled = m.IsDisabled, DisabledReason = m.DisabledReason, DisabledNote = m.DisabledNote, DisabledAt = m.DisabledAt, DisabledByName = m.DisabledByName,
            };
        }).ToList();
        // Dòng kiểu cũ (không còn hiệu lực) xuống cuối.
        return list.OrderBy(m => m.IsLegacy).ThenBy(m => m.IsDisabled).ThenBy(m => Array.IndexOf(WigoRoles.All, m.Role) is var i && i < 0 ? 99 : i).ThenBy(m => m.Contact).ToList();
    }

    public async Task<bool> IsSubmitterDisabledAsync(int projectId, string? userId) =>
        userId != null && await _ctx.ProjectMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId == userId && m.Status == ProjectMember.StatusDisabled);

    private async Task<string> ActorNameAsync(ClaimsPrincipal by)
    {
        var id = UserId(by);
        var name = id == null ? null : await _ctx.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.FullName ?? u.Email).FirstOrDefaultAsync();
        return name ?? by.Identity?.Name ?? "Người phụ trách";
    }

    private void Log(int projectId, string action, string actor, string? actorId, string detail) =>
        _ctx.AuditLogs.Add(new AuditLog { ProjectId = projectId, Action = action, ActorName = actor, ActorUserId = actorId, ActorRole = "lead", Detail = detail.Length > 1000 ? detail[..1000] : detail, CreatedAt = DateTime.UtcNow });

    public async Task AddOwnerAsync(int projectId, ClaimsPrincipal creator)
    {
        var id = UserId(creator);
        if (id == null) return;
        if (await _ctx.ProjectMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId == id)) return;
        _ctx.ProjectMembers.Add(new ProjectMember { ProjectId = projectId, UserId = id, Email = await EmailAsync(creator), DisplayName = await ActorNameAsync(creator), Role = WigoRoles.Owner, CreatedAt = DateTime.UtcNow, AddedBy = "Tự động khi tạo dự án" });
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
        string contact;
        if (identifier.Contains('@'))
        {
            var email = identifier.ToLowerInvariant();
            if (!System.Net.Mail.MailAddress.TryCreate(email, out _)) return (false, "Email không hợp lệ.");
            account = await _ctx.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == email.ToUpper());
            contact = email;
        }
        else
        {
            var phone = NormalizePhone(identifier);
            if (phone == null) return (false, "Nhập email hoặc số điện thoại di động hợp lệ (ví dụ 0768 738 714).");
            account = await FindByPhoneAsync(phone);
            contact = phone;
        }
        // 1w1 đợt D: không cấp trước cho email/SĐT chưa có tài khoản (email chưa xác minh nên có thể bị chiếm); mời qua link rồi duyệt.
        if (account == null)
            return (false, "Người này chưa có tài khoản. Hãy gửi link mời tham gia (mục Link mời) để họ đăng ký và gửi yêu cầu.");

        var allowed = WigoRoles.AllowedFor((await SystemRolesAsync(new[] { account.Id })).GetValueOrDefault(account.Id) ?? new());
        if (!allowed.Contains(role)) return (false, DeniedRoleMessage(role, allowed));

        var existing = await _ctx.ProjectMembers.FirstOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == account.Id);
        if (existing != null)
            return (false, existing.IsDisabled ? "Người này đang bị vô hiệu hóa trong dự án. Hãy mở lại ở danh sách thành viên." : "Người này đã có vai trò trong dự án.");

        var actor = await ActorNameAsync(by);
        // First grant on a project without any row: lock it to the current lead as owner so they keep access.
        if (!await _ctx.ProjectMembers.AnyAsync(m => m.ProjectId == projectId))
        {
            var myId = UserId(by);
            if (myId != null && myId != account.Id)
                _ctx.ProjectMembers.Add(new ProjectMember { ProjectId = projectId, UserId = myId, Email = await EmailAsync(by), DisplayName = actor, Role = WigoRoles.Owner, CreatedAt = DateTime.UtcNow, AddedBy = actor });
        }

        var email2 = string.IsNullOrWhiteSpace(account.Email) ? null : account.Email.Trim().ToLowerInvariant();
        _ctx.ProjectMembers.Add(new ProjectMember { ProjectId = projectId, UserId = account.Id, Email = email2, DisplayName = account.FullName, Role = role, CreatedAt = DateTime.UtcNow, AddedBy = actor });
        // Có yêu cầu tham gia đang chờ của người này thì coi như đã được duyệt.
        var pending = await _ctx.ProjectJoinRequests.Where(r => r.ProjectId == projectId && r.UserId == account.Id && r.Status == ProjectJoinRequest.Pending).ToListAsync();
        foreach (var r in pending) { r.Status = ProjectJoinRequest.Approved; r.DecidedAt = DateTime.UtcNow; r.DecidedByName = actor; r.DecisionNote = "Đã được cấp quyền trực tiếp."; }
        Log(projectId, "access_granted", actor, UserId(by), $"{contact} · {WigoRoles.Label(role)}");
        await _ctx.SaveChangesAsync();
        return (true, $"Đã cấp quyền {WigoRoles.Label(role)} cho {contact}.");
    }

    public async Task<(bool Ok, string Message)> GrantMembershipAsync(int projectId, string userId, string role, string addedBy)
    {
        if (!WigoRoles.All.Contains(role)) return (false, "Vai trò không hợp lệ.");
        var account = await _ctx.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (account == null) return (false, "Không tìm thấy tài khoản.");
        var allowed = await AllowedRolesForAsync(userId);
        if (!allowed.Contains(role)) return (false, DeniedRoleMessage(role, allowed));
        if (await _ctx.ProjectMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId == userId)) return (false, "Người này đã có dòng thành viên trong dự án.");
        _ctx.ProjectMembers.Add(new ProjectMember
        {
            ProjectId = projectId, UserId = userId, Email = string.IsNullOrWhiteSpace(account.Email) ? null : account.Email.Trim().ToLowerInvariant(),
            DisplayName = account.FullName, Role = role, CreatedAt = DateTime.UtcNow, AddedBy = addedBy,
        });
        return (true, string.Empty);
    }

    public async Task<(bool Ok, string Message)> ChangeRoleAsync(int projectId, int memberId, string role, ClaimsPrincipal by)
    {
        if (!WigoRoles.All.Contains(role)) return (false, "Vai trò không hợp lệ.");
        var m = await _ctx.ProjectMembers.FirstOrDefaultAsync(x => x.Id == memberId && x.ProjectId == projectId);
        if (m == null) return (false, "Không tìm thấy thành viên.");
        if (m.UserId == null) return (false, "Dòng cấp trước kiểu cũ không còn hiệu lực: hãy gỡ rồi gửi link mời.");
        if (m.IsDisabled) return (false, "Thành viên đang bị vô hiệu hóa: hãy mở lại trước khi đổi quyền.");
        var account = await _ctx.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == m.UserId);
        if (account != null)
        {
            var allowed = WigoRoles.AllowedFor((await SystemRolesAsync(new[] { account.Id })).GetValueOrDefault(account.Id) ?? new());
            if (!allowed.Contains(role)) return (false, DeniedRoleMessage(role, allowed));
        }
        if (m.Role == WigoRoles.Owner && role != WigoRoles.Owner && !await HasOtherActiveOwnerAsync(projectId, memberId))
            return (false, "Dự án cần ít nhất một Trưởng dự án.");
        var old = m.Role;
        var contact = m.Email ?? account?.PhoneNumber ?? "thành viên";
        m.Role = role;
        Log(projectId, "access_changed", await ActorNameAsync(by), UserId(by), $"{contact}: {WigoRoles.Label(old)} → {WigoRoles.Label(role)}");
        await _ctx.SaveChangesAsync();
        return (true, $"{contact} giờ là {WigoRoles.Label(role)}.");
    }

    private Task<bool> HasOtherActiveOwnerAsync(int projectId, int exceptMemberId) =>
        _ctx.ProjectMembers.AnyAsync(x => x.ProjectId == projectId && x.Id != exceptMemberId && x.Role == WigoRoles.Owner && x.Status == ProjectMember.StatusActive && x.UserId != null);

    public async Task<(bool Ok, string Message)> RemoveMemberAsync(int projectId, int memberId, ClaimsPrincipal by)
    {
        var m = await _ctx.ProjectMembers.FirstOrDefaultAsync(x => x.Id == memberId && x.ProjectId == projectId);
        if (m == null) return (false, "Không tìm thấy thành viên.");
        // Gỡ dòng bị vô hiệu hóa sẽ xóa dấu vết chặn và cho họ gửi lại yêu cầu: giữ nguyên trạng thái vô hiệu hóa.
        if (m.IsDisabled) return (false, "Mở lại trước khi gỡ, hoặc giữ ở trạng thái vô hiệu hóa.");
        if (m.Role == WigoRoles.Owner && m.UserId != null && !await HasOtherActiveOwnerAsync(projectId, memberId))
            return (false, "Không thể xóa Trưởng dự án cuối cùng.");
        var contact = m.Email ?? (m.UserId == null ? null : await _ctx.Users.AsNoTracking().Where(u => u.Id == m.UserId).Select(u => u.PhoneNumber).FirstOrDefaultAsync()) ?? "thành viên";
        _ctx.ProjectMembers.Remove(m);
        Log(projectId, "access_removed", await ActorNameAsync(by), UserId(by), $"{contact} ({WigoRoles.Label(m.Role)}){(m.UserId == null ? " · dòng cấp trước kiểu cũ" : "")}");
        await _ctx.SaveChangesAsync();
        return (true, $"Đã thu hồi quyền của {contact}.");
    }

    public async Task<(bool Ok, string Message)> DisableMemberAsync(int projectId, int memberId, string reason, string? note, ClaimsPrincipal by)
    {
        if (!WigoMemberStatus.Reasons.Contains(reason)) return (false, "Hãy chọn lý do vô hiệu hóa.");
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (reason == WigoMemberStatus.Other && note == null) return (false, "Lý do \"Khác\" cần ghi chú cụ thể.");
        if (note is { Length: > 500 }) note = note[..500];
        var m = await _ctx.ProjectMembers.FirstOrDefaultAsync(x => x.Id == memberId && x.ProjectId == projectId);
        if (m == null) return (false, "Không tìm thấy thành viên.");
        if (m.UserId == null) return (false, "Dòng cấp trước kiểu cũ không còn hiệu lực: chỉ có thể gỡ.");
        if (m.IsDisabled) return (false, "Thành viên này đã bị vô hiệu hóa.");
        if (m.UserId == UserId(by)) return (false, "Bạn không thể tự vô hiệu hóa chính mình.");
        if (m.Role == WigoRoles.Owner && !await HasOtherActiveOwnerAsync(projectId, memberId))
            return (false, "Không thể vô hiệu hóa Trưởng dự án cuối cùng.");

        var actor = await ActorNameAsync(by);
        var contact = m.Email ?? await _ctx.Users.AsNoTracking().Where(u => u.Id == m.UserId).Select(u => u.PhoneNumber).FirstOrDefaultAsync() ?? "thành viên";
        m.Status = ProjectMember.StatusDisabled;
        m.DisabledReason = reason; m.DisabledNote = note; m.DisabledAt = DateTime.UtcNow; m.DisabledByName = actor;
        Log(projectId, "member_disabled", actor, UserId(by), $"{contact} ({WigoRoles.Label(m.Role)}) · {WigoMemberStatus.ReasonLabel(reason)}{(note == null ? "" : ": " + note)}");
        await _ctx.SaveChangesAsync();
        return (true, $"Đã vô hiệu hóa {contact}. Người này không còn truy cập dự án và không gửi lại yêu cầu tham gia được.");
    }

    public async Task<(bool Ok, string Message)> EnableMemberAsync(int projectId, int memberId, ClaimsPrincipal by)
    {
        var m = await _ctx.ProjectMembers.FirstOrDefaultAsync(x => x.Id == memberId && x.ProjectId == projectId);
        if (m == null) return (false, "Không tìm thấy thành viên.");
        if (!m.IsDisabled) return (false, "Thành viên này đang hoạt động.");
        var contact = m.Email ?? (m.UserId == null ? null : await _ctx.Users.AsNoTracking().Where(u => u.Id == m.UserId).Select(u => u.PhoneNumber).FirstOrDefaultAsync()) ?? "thành viên";
        m.Status = ProjectMember.StatusActive;
        m.DisabledReason = null; m.DisabledNote = null; m.DisabledAt = null; m.DisabledByName = null;
        Log(projectId, "member_enabled", await ActorNameAsync(by), UserId(by), $"{contact} ({WigoRoles.Label(m.Role)})");
        await _ctx.SaveChangesAsync();
        return (true, $"Đã mở lại {contact}.");
    }
}
